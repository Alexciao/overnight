// The commands, the black cover and the shutdown warning.
// Built twice from the same source: overnight.exe (for terminals) and overnightw.exe (no console window, for the parts that stay running).
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Management;
using System.Runtime.InteropServices; using System.Threading; using System.Web.Script.Serialization; using System.Windows.Forms;

class Cover : Form {
  // see-through to the mouse, always on top, never in the taskbar, never takes the focus
  protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000; return p; } }
  protected override bool ShowWithoutActivation { get { return true; } }
  public Cover() { DoubleBuffered = true; }
  public static List<KeyValuePair<Placed, Image>> Cards = new List<KeyValuePair<Placed, Image>>();
  protected override void OnPaint(PaintEventArgs e) { foreach (var c in Cards) { var r = new Rectangle(c.Key.X - Left, c.Key.Y - Top, c.Key.W, c.Key.H); if (e.ClipRectangle.IntersectsWith(r)) e.Graphics.DrawImage(c.Value, r); } }
}
class Warning : Form { protected override bool ShowWithoutActivation { get { return true; } } protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x8; return p; } } }

static partial class Program {
  static Store store; static Engine eng; static string common; static bool fake;

  [STAThread] static int Main(string[] a) {
    Win.SetProcessDpiAwarenessContext((IntPtr)(-4));
    string verb = a.Length > 0 ? a[0].ToLowerInvariant() : "help"; if (verb == "--help" || verb == "-h" || verb == "/?") verb = "help";
    if (!Commands.ContainsKey(verb)) return Usage("there is no command \"" + a[0] + "\"." + Guess(verb, Commands.Keys), "");
    if (a.Skip(1).Any(x => x == "--help" || x == "-h" || x == "/?")) return ShowHelp(verb == "help" ? "" : verb);
    var o = new Dictionary<string, string>(); var words = new List<string>(); string wrong = Read(verb, a, o, words); if (wrong != null) return Usage(wrong, verb);
    if (verb == "help") return ShowHelp(words.Count > 0 ? words[0] : "");
    if (o.ContainsKey("--shutdown") && o.ContainsKey("--lock")) return Usage("choose --shutdown or --lock, not both", verb);
    if (o.ContainsKey("--only") && o.ContainsKey("--keep")) return Usage("choose --only or --keep, not both", verb);
    if (verb == "stop" && o.ContainsKey("--all") && o.ContainsKey("--as")) return Usage("choose --all or --as, not both", verb);
    var parts = new List<string>(); if (o.ContainsKey("--only") || o.ContainsKey("--keep")) { parts = PartList(o.ContainsKey("--only") ? o["--only"] : o["--keep"], out wrong); if (wrong != null) return Usage(wrong, verb); if (parts.Count == 0) return Usage("say which parts", verb); }
    double hours = 10; if (o.ContainsKey("--hours") && (!double.TryParse(o["--hours"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hours) || !(hours > 0 && hours <= 48))) return Usage("--hours must be more than 0 and at most 48", verb);
    fake = o.ContainsKey("--fake"); if (fake && !o.ContainsKey("--dir")) return Usage("--fake needs --dir", verb);
    try {
      store = new Store(o.ContainsKey("--dir") ? Path.GetFullPath(o["--dir"]) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Overnight"));
      if (fake) { Limits.File = store.At("claudeAgent.json"); Places.FakeSizes = store.At("screens.txt"); }
      common = " --dir \"" + store.Dir + "\"" + (fake ? " --fake" : "");
      eng = new Engine(store, fake ? (IHardware)new FakeHardware(store) : new RealHardware(WExe() + " _recover" + (o.ContainsKey("--dir") ? common : "")));
      string who = Caller(o); bool all = o.ContainsKey("--all"); var set = new CardStore(store).Settings();
      switch (verb) {
        case "start": return Start(who ?? "you", hours, o.ContainsKey("--dim") || set.Dim ? "dim" : null, o.ContainsKey("--only") ? parts : Engine.Parts.Except(parts).Except(set.Skip).ToList());
        case "stop": return Stop(all ? null : who, o.ContainsKey("--shutdown") ? "shutdown" : o.ContainsKey("--lock") ? "lock" : null, o.ContainsKey("--dry-run"));
        case "status": return o.ContainsKey("--json") ? StatusJson(who ?? "you") : Status();
        case "apply": case "patch": return ApplyState(who ?? "you", words, verb == "patch", o.ContainsKey("--dry-run"));
        case "show": return ShowCard(who ?? "you", words, o);
        case "hide": return HideCard(who, words, all);
        case "preview": return Preview(words, o);
        case "cards": return ListCards();
        case "settings": return SettingsCommand(words);
        case "_cover": return CoverMain(o["--night"]);
        case "_panel": return PanelMain(o["--night"]);
        case "_recover": return Recover();
        default: return ShutdownMain(o.ContainsKey("--seconds") ? int.Parse(o["--seconds"]) : 60, o.ContainsKey("--dry-run")); }
    } catch (Exception e) { if (store != null) store.Log("error in " + verb + ": " + e); Console.Error.WriteLine("Error: " + e.Message); return 1; } }

  static string WExe() { return "\"" + Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "overnightw.exe") + "\""; }
  // Windows' own management service starts it, so it does not die with the terminal or agent that asked, and does not keep their output open.
  static void Detach(string args) {
    if (!File.Exists(WExe().Trim('"'))) throw new Exception("overnightw.exe is missing next to overnight.exe; run build.ps1");
    try { using (var c = new ManagementClass("Win32_Process")) { var p = c.GetMethodParameters("Create"); p["CommandLine"] = WExe() + " " + args + common; p["CurrentDirectory"] = store.Dir; var r = c.InvokeMethod("Create", p, null); if (Convert.ToUInt32(r["ReturnValue"]) == 0) return; store.Log("WMI start answered " + r["ReturnValue"]); } }
    catch (Exception e) { store.Log("WMI start failed: " + e.Message); }
    Process.Start(new ProcessStartInfo(WExe().Trim('"'), args + common) { UseShellExecute = true, WorkingDirectory = store.Dir }); }

  static int Start(string who, double hours, string mode, List<string> parts) {
    if (parts.Count == 0) throw new Exception("nothing is left to do; see: overnight settings");
    if (!parts.Contains("cover") && mode == null) mode = "dim";
    return store.Locked(() => {
      var s = store.Load(); eng.DropDeadHolds(s); if (s.Holds.Count == 0) s.Ending = null;   // an old wish to shut down must not come true another night
      DropCards(s.Holds.Keys.Concat(new[] { who }));
      Hold was; bool had = s.Holds.TryGetValue(who, out was); s.Holds[who] = new Hold { AtEnd = had ? was.AtEnd : null, Session = eng.Hw.Session(), UntilUtcTicks = DateTime.UtcNow.AddHours(hours).Ticks };
      bool active = s.On && s.Run != null && store.IsHeld("cover.lock");
      if (active) { store.Save(s); store.Log("start for " + who + ", already on"); Console.WriteLine((had ? "Already on for " : "Already on. It now also waits for ") + Short(who) + "." + (mode != s.Mode || !Engine.Parts.All(p => s.Has(p) == parts.Contains(p)) ? " It keeps the parts and options it was started with." : "")); return 0; }
      s.On = true; s.Mode = mode; s.Parts = parts; s.Run = Guid.NewGuid().ToString("N"); store.Log("start for " + who);
      List<string> warn;
      try { warn = eng.Darken(s, false); Detach("_cover --night " + s.Run);
        var until = DateTime.UtcNow.AddSeconds(15); while (!CoverReady(s.Run)) { if (DateTime.UtcNow > until) throw new Exception("the black cover did not appear"); Thread.Sleep(50); }
      } catch (Exception e) { if (!had) s.Holds.Remove(who); eng.End(s, "start failed: " + e.Message); throw new Exception(e.Message + ". Everything was put back."); }
      foreach (var w in warn) Console.WriteLine("Note: " + w);
      Console.WriteLine("On for " + Short(who) + ": " + Describe(s) + ".");
      if (!s.Has("cover")) Console.WriteLine("The screens are not covered, so only \"overnight stop\" ends it, not the mouse or keyboard."); return 0; }); }
  static string Describe(State s) {
    int off = s.Screens.Values.Count(x => x.Off), dim = s.Mode == "black" || !s.Has("screens") ? 0 : s.Screens.Count - off; var r = new List<string>();
    if (s.Has("cover")) r.Add("all screens covered in black"); if (off > 0) r.Add(off + " turned off"); if (dim > 0) r.Add(dim + " dimmed"); if (s.Has("sound")) r.Add("sound muted (" + s.Sounds.Count + " devices)");
    r.AddRange(s.Lights.Values.Select(x => x.Name + " dark")); return r.Count == 0 ? "nothing to change on this PC" : string.Join(", ", r); }
  static bool CoverReady(string run) { try { return File.ReadAllText(store.At("cover.ready")).StartsWith(run) && store.IsHeld("cover.lock"); } catch (IOException) { return false; } }

  static int Stop(string who, string end, bool dry) {
    List<string> left = null; string then = null; string others = "";
    store.Locked(() => {
      var s = store.Load(); eng.DropDeadHolds(s);
      if (who == null) { others = string.Join(", ", s.Holds.Keys.Where(k => k != "you").Select(Short)); s.Holds.Clear(); s.Ending = null; then = end; }
      else { Hold own; if (end == null && s.Holds.TryGetValue(who, out own)) end = own.AtEnd; bool mine = s.Holds.Remove(who); if (s.Holds.Count > 0) { if (end != null && s.Ending != "shutdown" && !dry) s.Ending = end; store.Save(s); store.Log("stop for " + who + ", others still work"); DropCards(s.Holds.Keys); others = string.Join(", ", s.Holds.Keys.Select(Short)); then = s.Ending; return 0; }
        then = end == "shutdown" || (mine && s.Ending == "shutdown") ? "shutdown" : end ?? (mine ? s.Ending : null); s.Ending = null; }
      if (s.On || s.AnythingSaved) left = eng.End(s, "stop for " + (who ?? "all")); else { left = new List<string>(); store.Save(s); }
      DropCards(s.Holds.Keys);
      return 0; });
    if (left == null) { Console.WriteLine("Your part is over. It stays dark, because others still work: " + others + "." + (then == null ? "" : " When the last one stops: " + then + ".")); return 0; }
    if (!WaitCoverGone()) left.Add("The black cover did not close by itself; it was ended.");
    Console.WriteLine(left.Count == 0 ? "Off. Everything is as it was." : "Off, but not everything is back:");
    foreach (var l in left) Console.WriteLine("- " + l); if (left.Count > 0) Console.WriteLine("The saved values are kept. They are tried again at the next stop and at the next sign-in.");
    if (who == null && others != "") Console.WriteLine("Note: still working: " + others + ".");
    if (then != null && dry) Console.WriteLine("Dry run: now it would " + (then == "lock" ? "lock the PC." : "shut down the PC after a 60-second warning."));
    else if (then != null) { Finish(then); Console.WriteLine(then == "lock" ? "The PC is locked." : "The PC shuts down in 60 seconds. A window on the screen can cancel it."); }
    return left.Count == 0 ? 0 : 2; }
  static void Finish(string then) { store.Log("then: " + then); if (then == "lock") eng.Hw.Lock(); else Detach("_shutdown" + (fake ? " --seconds 4" : "")); }
  static bool WaitCoverGone() {
    using (var f = store.WaitHold("cover.lock", 10000)) if (f != null) return true;
    try { var p = Process.GetProcessById(int.Parse(File.ReadAllText(store.At("cover.ready")).Split(' ')[1])); if (p.ProcessName == "overnightw") p.Kill(); } catch { } return false; }

  static int Status() {
    var s = store.Load(); bool cover = store.IsHeld("cover.lock"); string ses = eng.Hw.Session(), me = Caller(new Dictionary<string, string>());
    var live = s.Holds.Where(h => h.Value.Session == ses && h.Value.UntilUtcTicks > DateTime.UtcNow.Ticks).ToList();
    Console.WriteLine(s.On && cover ? "On: " + Describe(s) + "." : s.On ? "Broken off: the cover is gone. Run overnight stop, or start again." : "Off." + (s.Note == null ? "" : " Last time it ended " + s.Note + "."));
    if (live.Count > 0) Console.WriteLine("\nWorking"); foreach (var h in live) Console.WriteLine("  " + h.Key + (h.Key == me ? " (this session)" : "") + ", until " + new DateTime(h.Value.UntilUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " at most");
    if (s.Ending != null && live.Count > 0) Console.WriteLine("  When the last one stops: " + s.Ending);
    var cards = new CardStore(store).All().Where(c => live.Any(h => h.Key == c.Owner)).ToList(); if (cards.Count > 0) Console.WriteLine("\nCards"); foreach (var c in cards) Console.WriteLine("  " + c.Id.PadRight(12) + Where(c) + ", by " + Short(c.Owner));
    Action<string, string, string> line = (name, now, back) => Console.WriteLine("  " + name.PadRight(48) + " " + now + (back == null ? "" : "  -> goes back to " + back));
    var seen = new HashSet<string>(); Console.WriteLine("\nScreens");
    eng.Hw.EachScreen(d => { var v = d.Get(); var p = d.Power(); SavedScreen x; seen.Add(d.Id); line(d.Name, (p != null && p != 1 ? "off" : v == null ? "does not answer brightness commands" : "brightness " + v), s.Screens.TryGetValue(d.Id, out x) ? x.Value.ToString() : null); });
    Console.WriteLine("\nSound"); eng.Hw.EachSound(d => { var v = d.Get(); SavedSound x; seen.Add(d.Id); line(d.Name, v == null ? "does not answer" : Volume(v), s.Sounds.TryGetValue(d.Id, out x) ? Volume(x) : null); });
    bool any = false; eng.Hw.EachLight(d => { if (!any) Console.WriteLine("\nLights"); any = true; var v = d.Get(); SavedLight x; bool saved = s.Lights.TryGetValue(d.Id, out x); seen.Add(d.Id); line(d.Name + " (" + d.Part + ")", v == null ? "cannot be read, so it is left alone" : saved || v == d.Dark ? "dark" : Bright(d.Part, v), saved ? Bright(d.Part, x.Value) : null); });
    var lost = s.Screens.Where(x => !seen.Contains(x.Key)).Select(x => x.Value.Name).Concat(s.Sounds.Where(x => !seen.Contains(x.Key)).Select(x => x.Value.Name)).Concat(s.Lights.Where(x => !seen.Contains(x.Key)).Select(x => x.Value.Name)).ToList();
    if (lost.Count > 0) Console.WriteLine("\nNot connected, still to be put back: " + string.Join(", ", lost));
    return 0; }
  static string Volume(SavedSound v) { return Math.Round(v.Volume * 100) + "%" + (v.Muted ? ", muted" : ""); }
  static string Bright(string part, string v) { return part == "keyboard" ? "on" : "brightness " + v; }

  // Runs at the next sign-in if values were still waiting, for example after a power cut. A screen or sound device can appear a little late.
  static int Recover() {
    for (int i = 0; i < 24; i++) {
      bool done = store.Locked(() => { var s = store.Load(); if (s.On && store.IsHeld("cover.lock")) return true; if (!s.On && !s.AnythingSaved) return true; if (s.On) { s.On = false; s.Note = "ended by a crash or restart"; } return eng.Restore(s, 1).Count == 0; });
      if (done) return 0; Thread.Sleep(fake ? 100 : 5000); }
    return 2; }

  // ---- the cover ----
  [StructLayout(LayoutKind.Sequential)] struct MS { public int x, y; public uint data, flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct KB { public uint vk, scan, flags, time; public IntPtr extra; }
  delegate IntPtr HookCB(int code, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte a, uint f);
  [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int c, uint f);
  [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookCB cb, IntPtr mod, uint t);
  [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
  [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
  static List<Cover> covers = new List<Cover>(); static HookCB mk, kk; static IntPtr mouseHook, keyHook; static int px, py, moved; static uint from; static volatile bool ending; static string run; static FileStream coverLock;

  static void Place() {
    var s = Win.Screens();
    while (covers.Count < s.Count) { var c = new Cover { FormBorderStyle = FormBorderStyle.None, BackColor = Color.Black, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None };
      // 254 of 255: not fully solid, so Windows still counts the apps below as visible and they keep drawing. 0x11: left out of screenshots and recordings.
      var h = c.Handle; SetLayeredWindowAttributes(h, 0, 254, 2); c.Show(); store.Log("cover shown, left out of captures: " + SetWindowDisplayAffinity(h, 0x11)); covers.Add(c); }
    for (int i = 0; i < covers.Count; i++) { if (i >= s.Count) { covers[i].Hide(); continue; } if (!covers[i].Visible) covers[i].Show(); var r = s[i].Value; SetWindowPos(covers[i].Handle, (IntPtr)(-1), r.L, r.T, r.R - r.L, r.B - r.T, 0x10); } }

  // why == null: a stop command already ended the mode and puts things back itself.
  static void CloseCover(string why) {
    if (ending) return; ending = true;
    // Let go of the mouse and keyboard first: Windows makes every movement wait for this thread, which is busy below for a second or more.
    if (mouseHook != IntPtr.Zero) store.Log("mouse and keyboard released: " + (UnhookWindowsHookEx(mouseHook) & UnhookWindowsHookEx(keyHook)));
    foreach (var c in covers) c.Hide(); string then = null;
    // Nobody else puts things back now, so one failure, such as a file that is blocked for a moment, must not be the end of it.
    for (int n = 0; n < 10; n++) try {
        if (why != null) store.Locked(() => { var s = store.Load(); if (!s.On && n > 0 && s.AnythingSaved) { eng.Restore(s, 6); return 0; } if (!s.On || s.Run != run) return 0; s.Holds.Remove("you");   /* your own start is over once you are back; agents still count */ if (why == "no one is working any more") { eng.DropDeadHolds(s); if (s.Holds.Count == 0) { then = s.Ending; s.Ending = null; } } eng.End(s, why); return 0; });
        break; } catch (Exception e) { store.Log("closing the cover, will try again: " + e.Message); Thread.Sleep(1000); }
    try { if (then != null) Finish(then); } catch (Exception e) { store.Log("after closing the cover: " + e); }
    if (coverLock != null) coverLock.Dispose(); Application.Exit(); }

  // Shows what the drawing process made. That process only runs while there is something to draw.
  static Process panel; static DateTime panelAt, layoutAt; static bool aged; static CardStore cardStore; static JavaScriptSerializer json = new JavaScriptSerializer();
  static void CardsTick() {
    if (cardStore == null) cardStore = new CardStore(store); string frames = store.At("frames"), file = Path.Combine(frames, "layout.json");
    if (panel != null && panel.HasExited) { panel.Dispose(); panel = null; }
    if (panel == null && (DateTime.UtcNow - panelAt).TotalSeconds > 3 && cardStore.Stamp() != 0) {
      string seen = File.Exists(Path.Combine(frames, "seen")) ? File.ReadAllText(Path.Combine(frames, "seen")) : ""; bool news = seen != cardStore.Stamp().ToString();
      if (panelAt == DateTime.MinValue ? cardStore.Any() : news || !aged && cardStore.Any() && (DateTime.UtcNow - panelAt).TotalMinutes > 11) {   // once more after 11 minutes, to write "updated ..." under old cards
        aged = !news && panelAt != DateTime.MinValue; panelAt = DateTime.UtcNow; panel = Process.Start(new ProcessStartInfo(WExe().Trim('"'), "_panel --night " + run + common) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = store.Dir }); try { panel.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { } } }
    if (fake || !File.Exists(file) || File.GetLastWriteTimeUtc(file) == layoutAt) return;
    var t = File.GetLastWriteTimeUtc(file); var l = json.Deserialize<Layout>(CardStore.ReadText(file)); if (l.Run != run) return;
    var old = Cover.Cards; var fresh = new List<KeyValuePair<Placed, Image>>();
    foreach (var p in l.Items) { var same = old.FirstOrDefault(x => x.Key.File == p.File); fresh.Add(new KeyValuePair<Placed, Image>(p, same.Value ?? new Bitmap(new MemoryStream(File.ReadAllBytes(Path.Combine(frames, p.File)))))); }
    Cover.Cards = fresh; layoutAt = t;
    // Repaint only the places where something changed.
    foreach (var x in old.Where(x => !fresh.Any(y => y.Key.File == x.Key.File && y.Key.X == x.Key.X && y.Key.Y == x.Key.Y)).Concat(fresh.Where(x => !old.Any(y => y.Key.File == x.Key.File && y.Key.X == x.Key.X && y.Key.Y == x.Key.Y)))) foreach (var c in covers) c.Invalidate(new Rectangle(x.Key.X - c.Left, x.Key.Y - c.Top, x.Key.W, x.Key.H));
    foreach (var x in old) if (!fresh.Any(y => y.Value == x.Value)) x.Value.Dispose(); }

  static int CoverMain(string id) {
    run = id; coverLock = store.WaitHold("cover.lock", 12000); if (coverLock == null) { store.Log("an older cover did not close"); return 1; }
    var ctx = new WindowsFormsSynchronizationContext(); SynchronizationContext.SetSynchronizationContext(ctx);
    var born = Stopwatch.StartNew(); var started = store.Load(); bool cover = started.Has("cover");
    if (!fake) SetThreadExecutionState(0x80000000 | 0x1 | (cover || started.Has("screens") ? 0x2u : 0));
    if (!fake) Microsoft.Win32.SystemEvents.SessionEnding += (x, e) => { try { CloseCover("Windows was shutting down"); } catch { } };
    if (!fake && cover) {
      // Windows was told above not to turn the screens off: apps such as Studio stop drawing then.
      Place();
      Action<string> touched = why => { if (!ending && born.ElapsedMilliseconds > 3000) ctx.Post(delegate { CloseCover(why); }, null); };   // 3 s to let go of the mouse after starting it
      // Input made by programs (the "injected" flags) does not count, only a real hand.
      mk = delegate(int c, IntPtr w, IntPtr l) { if (c >= 0) { var m = (MS)Marshal.PtrToStructure(l, typeof(MS)); if ((m.flags & 1) == 0) { if ((int)w == 0x200) { if (m.time - from > 1500) { from = m.time; moved = 0; px = m.x; py = m.y; } moved = Math.Max(moved, Math.Abs(m.x - px) + Math.Abs(m.y - py)); if (moved > 120) touched("the mouse was moved"); } else if ((int)w == 0x201 || (int)w == 0x204) touched("the mouse was clicked"); } } return CallNextHookEx(IntPtr.Zero, c, w, l); };
      kk = delegate(int c, IntPtr w, IntPtr l) { if (c >= 0 && ((int)w == 0x100 || (int)w == 0x104)) { var k = (KB)Marshal.PtrToStructure(l, typeof(KB)); if ((k.flags & 0x10) == 0) touched("a key was pressed"); } return CallNextHookEx(IntPtr.Zero, c, w, l); };
      var mod = GetModuleHandle(null); mouseHook = SetWindowsHookEx(14, mk, mod, 0); keyHook = SetWindowsHookEx(13, kk, mod, 0); if (mouseHook == IntPtr.Zero || keyHook == IntPtr.Zero) { store.Log("cannot watch mouse and keyboard, so no cover"); return 1; }
      Microsoft.Win32.SystemEvents.SessionSwitch += (x, e) => { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) touched("the PC was unlocked"); };
    }
    File.WriteAllText(store.At("cover.ready"), run + " " + Process.GetCurrentProcess().Id);
    int tick = 0; string ses = eng.Hw.Session(), cardTrouble = null; var t = new System.Windows.Forms.Timer { Interval = fake ? 100 : 500 };
    t.Tick += delegate { if (ending) return; try {
        if (!fake && cover && ++tick % 2 == 0) Place();
        if (fake && File.Exists(store.At("touch"))) { File.Delete(store.At("touch")); CloseCover("a key was pressed"); return; }
        var s = store.Watch(); if (!s.On || s.Run != run) { CloseCover(null); return; }
        if (!s.Holds.Values.Any(h => h.Session == ses && h.UntilUtcTicks > DateTime.UtcNow.Ticks)) CloseCover("no one is working any more");
        if (!ending && cover) try { CardsTick(); } catch (Exception e) { if (e.Message != cardTrouble) store.Log("cards: " + (cardTrouble = e.Message)); }
      } catch (Exception e) { store.Log("cover: " + e.Message); } }; t.Start();
    // A screen can miss the first command, or not stay off, so check a few times in the first minute.
    new Thread(() => { for (int i = 0; i < 5 && !ending; i++) { Thread.Sleep(fake ? 500 : i == 0 ? 4000 : 10000); try { store.Locked(() => { var s = store.Load(); if (!ending && s.On && s.Run == run) eng.Darken(s, true); return 0; }); } catch (Exception e) { store.Log("retry: " + e.Message); } } }) { IsBackground = true }.Start();
    Application.Run(); return 0; }

  // ---- the shutdown warning ----
  static int ShutdownMain(int seconds, bool dry) {
    using (var one = store.TryHold("shutdown.lock")) { if (one == null) return 0; bool cancelled = false;
      if (fake) Thread.Sleep(seconds * 1000);
      else { var f = new Warning { Text = "Overnight", ClientSize = new Size(460, 150), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, Font = new Font("Segoe UI", 12) };
        var l = new Label { Dock = DockStyle.Top, Height = 85, TextAlign = ContentAlignment.MiddleCenter }; var b = new Button { Text = "Cancel", Width = 140, Height = 40, Left = 160, Top = 92 };
        f.Controls.Add(l); f.Controls.Add(b); b.Click += delegate { cancelled = true; f.Close(); }; f.FormClosing += (x, e) => { if (e.CloseReason == CloseReason.UserClosing && seconds > 0) cancelled = true; };
        Action show = () => l.Text = "The work is done.\nThis PC shuts down in " + seconds + " seconds."; show(); var t = new System.Windows.Forms.Timer { Interval = 1000 }; t.Tick += delegate { seconds--; show(); if (seconds <= 0) { t.Stop(); f.Close(); } }; t.Start(); Application.Run(f); }
      if (cancelled) { store.Log("shutdown cancelled on the screen"); return 0; }
      return store.Locked(() => { var s = store.Load(); eng.DropDeadHolds(s);
        if (s.Holds.Count > 0) { s.Ending = "shutdown"; store.Save(s); store.Log("shutdown waits: someone started working again"); return 0; }
        store.Log(dry ? "dry run: would shut down now" : "shutting down"); if (!dry) eng.Hw.Shutdown(); return 0; }); } }
}
