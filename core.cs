// The rules of the overnight mode: what is saved, who is still working, and when everything goes back.
// Nothing in this file touches the PC itself; that is in hardware.cs.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using System.Threading;
using System.Web.Script.Serialization;

public class SavedScreen { public string Name; public int Value; public bool Off; }   // Off: we turned it off, not only dimmed it
public class SavedSound { public string Name; public bool Muted; public float Volume; }
public class SavedLight { public string Name, Value; }
public class Hold { public string Session; public long UntilUtcTicks; public string AtEnd; }   // AtEnd: "lock" or "shutdown", for this one's next stop
public class State {
  public bool On;             // the mode should be on
  public string Run;          // which cover process belongs to this night
  public string Ending;       // "shutdown" or "lock", waiting for the last agent
  public string Mode;         // null, "dim" or "black": the darkest thing allowed this night
  public Dictionary<string, bool> CanOff = new Dictionary<string, bool>();   // learned per screen, kept between nights
  public List<string> Parts;  // what this night uses; null means everything
  public bool Has(string part) { return Parts == null || Parts.Contains(part); }
  public string Note;         // how the mode last ended
  public Dictionary<string, SavedScreen> Screens = new Dictionary<string, SavedScreen>();
  public Dictionary<string, SavedSound> Sounds = new Dictionary<string, SavedSound>();
  public Dictionary<string, SavedLight> Lights = new Dictionary<string, SavedLight>();
  public Dictionary<string, Hold> Holds = new Dictionary<string, Hold>();
  public bool AnythingSaved { get { return Screens.Count + Sounds.Count + Lights.Count > 0; } }
}

public class ScreenDevice { public string Id, Name; public Func<int?> Get; public Func<int, bool> Set, SetPower; public Func<int?> Power; public Func<bool?> CanOff; }   // Power: 1 on, 4 light sleep
public class SoundDevice { public string Id, Name; public Func<SavedSound> Get; public Action<SavedSound> Set; }
public interface IHardware {
  void EachScreen(Action<ScreenDevice> f);
  void EachSound(Action<SoundDevice> f);
  void EachLight(Action<LightDevice> f);
  string Session();                  // changes at every sign-in, so agents from before a restart do not count
  void RestoreAtSignIn(bool on);     // safety net for a crash or power cut
  void Shutdown(); void Lock();
}

public class Store {
  public readonly string Dir; string file;
  static JavaScriptSerializer json = new JavaScriptSerializer();
  public Store(string dir) { Dir = dir; Directory.CreateDirectory(dir); file = Path.Combine(dir, "state.json"); }
  public string At(string name) { return Path.Combine(Dir, name); }

  // A file that is held open is the lock. Windows lets go of it even if the process dies.
  public FileStream TryHold(string name) { try { return new FileStream(At(name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
  public FileStream WaitHold(string name, int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (true) { var f = TryHold(name); if (f != null || DateTime.UtcNow > end) return f; Thread.Sleep(40); } }
  public bool IsHeld(string name) { using (var f = TryHold(name)) return f == null; }
  public T Locked<T>(Func<T> f) { using (var l = WaitHold("state.lock", 60000)) { if (l == null) throw new Exception("another overnight command is stuck; its lock was not free after 60 seconds"); return f(); } }

  static State Read(string path) {
    using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) {
      var s = json.Deserialize<State>(r.ReadToEnd()); if (s == null) throw new InvalidDataException("empty state file"); return s; } }
  public State Load() {
    Exception why = null;
    for (int i = 0; i < 10; i++) {
      if (!File.Exists(file) && !File.Exists(file + ".bak")) return new State();
      foreach (var p in new[] { file, file + ".bak" }) { if (p != file && i < 5) continue; try { if (File.Exists(p)) return Read(p); } catch (Exception e) { why = e; } }
      Thread.Sleep(30); }
    throw new Exception("cannot read the saved values in " + file + (why == null ? "" : ": " + why.Message)); }
  // For the parts that keep running: reads the file only when it has changed.
  State cached; DateTime cachedAt;
  public State Watch() { var t = File.GetLastWriteTimeUtc(file); if (cached == null || t != cachedAt) { cached = Load(); cachedAt = t; } return cached; }
  // Written beside the old file and then swapped, so a crash never leaves half a file. The .bak is a second copy of the same values.
  public void Save(State s) {
    var tmp = file + ".tmp"; var bytes = Encoding.UTF8.GetBytes(json.Serialize(s));
    using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
    for (int i = 0; ; i++) try { if (!File.Exists(tmp)) { File.Copy(file, file + ".bak", true); return; } if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file); File.Copy(file, file + ".bak", true); return; } catch (IOException) { if (i > 40) throw; Thread.Sleep(25); } catch (UnauthorizedAccessException) { if (i > 40) throw; Thread.Sleep(25); } }
  public void Log(string s) { try { var p = At("overnight.log"); if (File.Exists(p) && new FileInfo(p).Length > 500000) File.Delete(p); File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + "\r\n"); } catch { } }
}

public class Engine {
  public static readonly string[] Parts = { "cover", "screens", "sound", "lights", "keyboard", "streamdeck" };
  public readonly Store Store; public readonly IHardware Hw;
  public Engine(Store s, IHardware h) { Store = s; Hw = h; }

  // Agents that ran out of time, or are from before a restart, no longer count.
  public void DropDeadHolds(State s) { string now = Hw.Session(); foreach (var k in s.Holds.Where(h => h.Value.Session != now || h.Value.UntilUtcTicks <= DateTime.UtcNow.Ticks).Select(h => h.Key).ToList()) { s.Holds.Remove(k); Store.Log("no longer counted: " + k); } }

  // Screens go as dark as they can: "off" if the screen has a light sleep it can be woken from, else "dim", else only the black cover.
  // s.Mode can ask for less: "dim" never turns a screen off, "black" leaves the screens' settings alone.
  // Saves first, then changes. "active" = the mode is running now, so what is saved must stay as it is.
  // When it is not running, a value left over from a failed restore is only replaced if the device clearly no longer has what we set.
  public List<string> Darken(State s, bool active) {
    var warn = new List<string>(); var seen = new HashSet<string>(); bool useScreens = s.Mode != "black" && s.Has("screens"), useSound = s.Has("sound"); var freshLights = new HashSet<string>();
    if (useScreens) Hw.EachScreen(d => { seen.Add(d.Id); int? v = d.Get(); SavedScreen old; s.Screens.TryGetValue(d.Id, out old);
      if (v == null) { if (old == null || !active) warn.Add("Screen " + d.Name + " does not answer brightness commands, so it is only covered in black."); return; }
      int? power = d.Power();
      if (old != null && (active || (old.Off ? power != 1 : v == 0))) return;
      if (s.Mode != "dim" && !s.CanOff.ContainsKey(d.Id)) { bool? can = d.CanOff(); if (can != null) s.CanOff[d.Id] = can.Value; }
      bool off; s.CanOff.TryGetValue(d.Id, out off);
      s.Screens[d.Id] = new SavedScreen { Name = d.Name, Value = v.Value, Off = off && s.Mode != "dim" && power == 1 }; });
    if (useSound) Hw.EachSound(d => { var v = d.Get(); if (v == null) { warn.Add("Sound device " + d.Name + " does not answer, so it is not muted."); return; }
      if (!s.Sounds.ContainsKey(d.Id) || (!active && !v.Muted)) s.Sounds[d.Id] = new SavedSound { Name = d.Name, Muted = v.Muted, Volume = v.Volume }; });
    if (s.Has("lights") || s.Has("keyboard") || s.Has("streamdeck")) Hw.EachLight(d => { if (!s.Has(d.Part) || active && s.Lights.ContainsKey(d.Id)) return; var v = d.Get(); if (v == null) { if (!active) warn.Add(d.Name + ": cannot tell how bright it is, so it stays as it is."); return; }
      if (!s.Lights.ContainsKey(d.Id) || v != d.Dark) s.Lights[d.Id] = new SavedLight { Name = d.Name, Value = v }; freshLights.Add(d.Id); });
    // Some screens look unplugged to Windows when they are off, or wake up by themselves. Those are only dimmed from now on.
    if (active) foreach (var x in s.Screens.Where(x => x.Value.Off && !seen.Contains(x.Key)).ToList()) NeverOff(s, x.Key, "disappeared from Windows when turned off", warn);
    if (s.AnythingSaved) Hw.RestoreAtSignIn(true);
    Store.Save(s);
    if (useSound) Hw.EachSound(d => { if (!s.Sounds.ContainsKey(d.Id)) return; var v = d.Get(); if (v == null || v.Muted) return; d.Set(new SavedSound { Muted = true, Volume = v.Volume }); v = d.Get(); if (v == null || !v.Muted) warn.Add("Could not mute " + d.Name + "."); });
    if (useScreens) Hw.EachScreen(d => { SavedScreen x; if (!s.Screens.TryGetValue(d.Id, out x)) return;
      if (x.Off) { if (d.Power() != 1) return; if (!active && d.SetPower(4)) { Store.Log("turned off: " + d.Name); return; }
        NeverOff(s, d.Id, active ? "did not stay off" : "did not accept being turned off", warn); x.Off = false; }
      if (d.Get() != 0 && !d.Set(0)) warn.Add("Could not dim screen " + d.Name + ", so it is only covered in black."); });
    if (freshLights.Count > 0) Hw.EachLight(d => { if (freshLights.Contains(d.Id) && !d.Set(d.Dark)) warn.Add("Could not turn off " + d.Name + "."); });
    Store.Save(s);
    foreach (var w in warn) Store.Log(w);
    return warn; }
  void NeverOff(State s, string id, string why, List<string> warn) { bool can; if (s.CanOff.TryGetValue(id, out can) && !can) return; s.CanOff[id] = false; warn.Add("Screen " + s.Screens[id].Name + " " + why + ". From now on it is only dimmed."); }

  // A saved value is only forgotten once the device confirms that it has it again.
  public List<string> Restore(State s, int tries) {
    var present = new HashSet<string>(); bool waking = s.Screens.Values.Any(x => x.Off); if (waking && tries > 1) tries = 14;   // a screen needs a few seconds to wake
    for (int i = 0; i < tries && s.AnythingSaved; i++) {
      if (i > 0) Thread.Sleep(400);
      present.Clear();
      // Screens first: the sound of a screen can be missing until it is awake.
      Hw.EachScreen(d => { SavedScreen want; if (!s.Screens.TryGetValue(d.Id, out want)) return; present.Add(d.Id); if (want.Off && d.Power() != 1) { d.SetPower(1); if (d.Power() != 1) return; } d.Set(want.Value); if (d.Get() == want.Value) { s.Screens.Remove(d.Id); Store.Log("brightness back: " + d.Name + ", " + want.Value); } });
      Hw.EachSound(d => { SavedSound want; if (!s.Sounds.TryGetValue(d.Id, out want)) return; present.Add(d.Id); d.Set(want); var v = d.Get(); if (v != null && v.Muted == want.Muted && Math.Abs(v.Volume - want.Volume) < 0.011) { s.Sounds.Remove(d.Id); Store.Log("sound back: " + d.Name + ", " + Math.Round(want.Volume * 100) + "%" + (want.Muted ? ", muted" : "")); } });
      if (s.Lights.Count > 0) Hw.EachLight(d => { SavedLight want; if (!s.Lights.TryGetValue(d.Id, out want)) return; present.Add(d.Id); if (d.Set(want.Value)) { s.Lights.Remove(d.Id); Store.Log("lights back: " + d.Name + ", " + want.Value); } });
      if (s.Screens.Keys.Concat(s.Sounds.Keys).Concat(s.Lights.Keys).All(k => !present.Contains(k)) && (!waking || i >= 8)) break; }   // what is left is not connected
    Hw.RestoreAtSignIn(s.AnythingSaved);
    Store.Save(s);
    var left = s.Screens.Select(x => "Screen " + x.Value.Name + " is NOT back " + (x.Value.Off ? "on (press its power button if it stays dark), " : "") + "to brightness " + x.Value.Value + (present.Contains(x.Key) ? "" : " (not connected)"))
      .Concat(s.Sounds.Select(x => "Sound of " + x.Value.Name + " is NOT back" + (present.Contains(x.Key) ? "" : " (not connected)")))
      .Concat(s.Lights.Select(x => x.Value.Name + ": light is NOT back to " + x.Value.Value + (present.Contains(x.Key) ? "" : " (not connected)"))).ToList();
    foreach (var l in left) Store.Log(l);
    return left; }

  public List<string> End(State s, string note) { s.On = false; s.Note = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ": " + note; Store.Log("ends: " + note); Store.Save(s); return Restore(s, 6); }
}
