// The real PC (screens over DDC/CI, sound, sign-in entry, shutdown, lock) and a pretend one for the tests.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Threading;
using System.Web.Script.Serialization; using Microsoft.Win32;

public static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct PM { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct MI { public int size; public RECT mon, work; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct DD { public int size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string key; }
  public delegate bool EnumCB(IntPtr m, IntPtr dc, ref RECT r, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumCB cb, IntPtr l);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MI i);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, uint n, ref DD d, uint flags);
  [DllImport("user32.dll", SetLastError = true)] public static extern bool LockWorkStation();
  [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
  [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PM[] a);
  [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitor(IntPtr h);
  [DllImport("dxva2.dll")] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte c, IntPtr t, out uint cur, out uint max);
  [DllImport("dxva2.dll")] static extern bool GetCapabilitiesStringLength(IntPtr h, out uint n);
  [DllImport("dxva2.dll", CharSet = CharSet.Ansi)] static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr h, System.Text.StringBuilder s, uint n);
  // What the screen says about itself, such as "... D6(01 04 05) ..."
  public static string Abilities(IntPtr h) { for (int t = 0; t < 4; t++) { uint n; if (GetCapabilitiesStringLength(h, out n)) { var b = new System.Text.StringBuilder((int)n + 1); if (CapabilitiesRequestAndCapabilitiesReply(h, b, n)) return b.ToString(); } Thread.Sleep(150); } return null; }
  [DllImport("dxva2.dll")] public static extern bool SetVCPFeature(IntPtr h, byte c, uint v);
  public static List<KeyValuePair<IntPtr, RECT>> Screens() { var r = new List<KeyValuePair<IntPtr, RECT>>(); EnumCB cb = delegate(IntPtr m, IntPtr dc, ref RECT q, IntPtr l) { r.Add(new KeyValuePair<IntPtr, RECT>(m, q)); return true; }; EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero); GC.KeepAlive(cb); return r; }
  // A name that stays the same after a restart, unlike the screen number or its size.
  public static string StableId(IntPtr m, int i) {
    var mi = new MI(); mi.size = Marshal.SizeOf(mi); if (!GetMonitorInfo(m, ref mi)) return null;
    var d = new DD(); d.size = Marshal.SizeOf(d); if (EnumDisplayDevices(mi.device, (uint)i, ref d, 1) && !string.IsNullOrEmpty(d.id)) return d.id;
    return mi.device + "#" + i; }
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices); }
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMMDevice {
  [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int access, out IntPtr store); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAudioEndpointVolume {
  int a(IntPtr p); int b(IntPtr p); int c(out uint n); int d(float f, ref Guid g); [PreserveSig] int SetMasterVolumeLevelScalar(float f, ref Guid g); int f(out float v); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
  int h(uint c, float f, ref Guid g); int i(uint c, float f, ref Guid g); int j(uint c, out float f); int k(uint c, out float f); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }

public class RealHardware : IHardware {
  const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce", SessionKey = @"Software\OvernightSession";
  string recover; public RealHardware(string recoverCommand) { recover = recoverCommand; }

  public void EachScreen(Action<ScreenDevice> f) {
    foreach (var s in Win.Screens()) {
      string name = (s.Value.R - s.Value.L) + "x" + (s.Value.B - s.Value.T); uint n;
      if (!Win.GetNumberOfPhysicalMonitorsFromHMONITOR(s.Key, out n) || n == 0) { f(new ScreenDevice { Id = Win.StableId(s.Key, 0) ?? name, Name = name, Get = () => null, Set = v => false, Power = () => null, SetPower = v => false, CanOff = () => null }); continue; }
      var a = new Win.PM[n]; if (!Win.GetPhysicalMonitorsFromHMONITOR(s.Key, n, a)) { f(new ScreenDevice { Id = Win.StableId(s.Key, 0) ?? name, Name = name, Get = () => null, Set = v => false, Power = () => null, SetPower = v => false, CanOff = () => null }); continue; }
      for (int i = 0; i < n; i++) { var h = a[i].h; try { f(new ScreenDevice { Id = Win.StableId(s.Key, i) ?? name + "#" + i, Name = name,
          // Screens sometimes miss a question, so ask a few times.
          Get = () => { uint cur, max; for (int t = 0; t < 4; t++) { if (Win.GetVCPFeatureAndVCPFeatureReply(h, 0x10, IntPtr.Zero, out cur, out max)) return (int?)cur; Thread.Sleep(80); } return null; },
          Set = v => { bool ok = false; for (int t = 0; t < 4 && !ok; t++) { ok = Win.SetVCPFeature(h, 0x10, (uint)v); Thread.Sleep(120); } return ok; },
          Power = () => { uint cur, max; for (int t = 0; t < 4; t++) { if (Win.GetVCPFeatureAndVCPFeatureReply(h, 0xD6, IntPtr.Zero, out cur, out max)) return (int?)cur; Thread.Sleep(80); } return null; },
          SetPower = v => { bool ok = false; for (int t = 0; t < 4 && !ok; t++) { ok = Win.SetVCPFeature(h, 0xD6, (uint)v); Thread.Sleep(300); } return ok; },
          // Only 04, the light sleep. With 05, the full off, a screen may need its button to come back, or look unplugged to Windows.
          CanOff = () => { var s2 = Win.Abilities(h); if (s2 == null) return null; var m = System.Text.RegularExpressions.Regex.Match(s2, @"(?<![0-9A-Fa-f])D6\s*\(([^)]*)\)"); return (bool?)(m.Success && m.Groups[1].Value.Split(' ').Contains("04")); } }); } finally { Win.DestroyPhysicalMonitor(h); } } } }

  public void EachSound(Action<SoundDevice> f) {
    IMMDeviceCollection all; uint n; if (((IMMDeviceEnumerator)new MMDeviceEnumeratorCom()).EnumAudioEndpoints(0, 1, out all) != 0 || all.GetCount(out n) != 0) return;
    for (uint i = 0; i < n; i++) { IMMDevice d; string id; if (all.Item(i, out d) != 0 || d.GetId(out id) != 0) continue;
      Guid iid = typeof(IAudioEndpointVolume).GUID, none = Guid.Empty; object o; var v = d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 ? (IAudioEndpointVolume)o : null;
      f(new SoundDevice { Id = id, Name = SoundName(id),
        Get = () => { float vol; bool m; return v != null && v.GetMasterVolumeLevelScalar(out vol) == 0 && v.GetMute(out m) == 0 ? new SavedSound { Volume = vol, Muted = m } : null; },
        Set = w => { if (v == null) return; float vol; if (v.GetMasterVolumeLevelScalar(out vol) == 0 && Math.Abs(vol - w.Volume) > 0.004) v.SetMasterVolumeLevelScalar(w.Volume, ref none); v.SetMute(w.Muted, ref none); } }); } }
  public void EachLight(Action<LightDevice> f) { foreach (var d in Lights.All()) f(d); }
  static string SoundName(string id) { try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + id.Substring(id.LastIndexOf('{')) + @"\Properties")) return k.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") + " (" + k.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") + ")"; } catch { return id; } }

  // Windows itself forgets a "volatile" registry key at sign-out, shutdown or crash.
  public string Session() { using (var k = Registry.CurrentUser.CreateSubKey(SessionKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile)) { var v = k.GetValue("id") as string; if (v == null) k.SetValue("id", v = Guid.NewGuid().ToString("N")); return v; } }
  public void RestoreAtSignIn(bool on) { using (var k = Registry.CurrentUser.CreateSubKey(RunOnce)) { if (on) k.SetValue("Overnight", recover); else k.DeleteValue("Overnight", false); } }
  // Time 0 and no /f: Windows then does not force apps with unsaved work to close.
  public void Shutdown() { Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true }); }
  public void Lock() { if (!Win.LockWorkStation()) throw new Exception("Windows refused to lock the PC (error " + Marshal.GetLastWin32Error() + ")"); }
}

public static class Places {
  public static string FakeSizes = "";   // tests: a file such as "1080x1920 2560x1440"
  // Screen 1 is the main one, the others follow from left to right.
  public static List<ScreenPlace> Now(bool fake) {
    if (fake && File.Exists(FakeSizes)) { var sizes = File.ReadAllText(FakeSizes).Trim(); int x = 0, n = 0; return sizes.Split(' ').Select(s => { var p = s.Split('x').Select(int.Parse).ToArray(); var r = new ScreenPlace { Number = ++n, X = x, W = p[0], H = p[1], Id = "" + (char)('A' + n - 1) }; x += p[0]; return r; }).ToList(); }
    if (fake) return new List<ScreenPlace> { new ScreenPlace { Number = 1, W = 3440, H = 1440, Id = "A" }, new ScreenPlace { Number = 2, X = 3440, W = 1920, H = 1080, Id = "B" } };
    var l = Win.Screens().Select(s => new ScreenPlace { X = s.Value.L, Y = s.Value.T, W = s.Value.R - s.Value.L, H = s.Value.B - s.Value.T, Id = Win.StableId(s.Key, 0) }).OrderBy(s => s.X == 0 && s.Y == 0 ? 0 : 1).ThenBy(s => s.X).ThenBy(s => s.Y).ToList();
    for (int i = 0; i < l.Count; i++) l[i].Number = i + 1; return l; }
}
public class FakeScreen { public string Name; public int Value; public bool Broken, Unplugged, CanOff, WakesItself, Vanishes, NoWake; public int Power = 1; }
public class FakeSound { public string Name; public bool Muted; public float Volume; }
public class FakeLight { public string Name, Part, Value; public bool Broken; }
public class FakePc { public Dictionary<string, FakeLight> Lights = new Dictionary<string, FakeLight>(); public string Session = "1"; public bool AtSignIn; public string Ended = ""; public Dictionary<string, FakeScreen> Screens; public Dictionary<string, FakeSound> Sounds; }
public class FakeHardware : IHardware {
  Store store; static JavaScriptSerializer json = new JavaScriptSerializer(); public FakeHardware(Store s) { store = s; }
  T Use<T>(Func<FakePc, T> f) { using (var l = store.WaitHold("fake.lock", 10000)) { var p = store.At("fake.json"); var pc = json.Deserialize<FakePc>(File.ReadAllText(p)); var r = f(pc); File.WriteAllText(p, json.Serialize(pc)); return r; } }
  public void EachScreen(Action<ScreenDevice> f) { foreach (var k in Use(p => p.Screens.Where(s => !s.Value.Unplugged && !(s.Value.Vanishes && s.Value.Power != 1)).Select(s => new { s.Key, s.Value.Name }).ToList())) { var id = k.Key;
      f(new ScreenDevice { Id = id, Name = k.Name, Get = () => Use(p => p.Screens[id].Broken ? (int?)null : p.Screens[id].Value), Set = v => Use(p => { if (p.Screens[id].Broken) return false; p.Screens[id].Value = v; return true; }),
        Power = () => Use(p => p.Screens[id].Broken ? (int?)null : p.Screens[id].Power), CanOff = () => Use(p => (bool?)p.Screens[id].CanOff),
        SetPower = v => Use(p => { var x = p.Screens[id]; if (x.Broken) return false; if (!(v == 1 && x.NoWake) && !(v != 1 && x.WakesItself)) x.Power = v; return true; }) }); } }
  public void EachSound(Action<SoundDevice> f) { foreach (var k in Use(p => p.Sounds.Select(s => new { s.Key, s.Value.Name }).ToList())) { var id = k.Key;
      f(new SoundDevice { Id = id, Name = k.Name, Get = () => Use(p => new SavedSound { Volume = p.Sounds[id].Volume, Muted = p.Sounds[id].Muted }), Set = v => Use(p => { p.Sounds[id].Volume = v.Volume; p.Sounds[id].Muted = v.Muted; return 0; }) }); } }
  public void EachLight(Action<LightDevice> f) { foreach (var k in Use(p => p.Lights.Select(s => new { s.Key, s.Value.Name, s.Value.Part }).ToList())) { var id = k.Key;
      f(new LightDevice { Id = id, Name = k.Name, Part = k.Part, Get = () => Use(p => p.Lights[id].Value), Set = v => Use(p => { if (p.Lights[id].Broken) return false; p.Lights[id].Value = v; return true; }) }); } }
  // "Ended" also notes whether everything was back at that moment.
  int EndAs(string s) { return Use(p => { p.Ended += s + (p.Screens.Values.Any(x => x.Value == 0 || x.Power != 1) || p.Sounds.Values.All(x => x.Muted) || p.Lights.Values.Any(x => x.Value == "0") ? "-TOO-EARLY" : "") + ";"; return 0; }); }
  public string Session() { return Use(p => p.Session); } public void RestoreAtSignIn(bool on) { Use(p => p.AtSignIn = on); }
  public void Shutdown() { EndAs("shutdown"); } public void Lock() { EndAs("lock"); }
}
