// Lights: the PC's case, the keyboard, a Stream Deck. Each device says what it is set to (as text), and can be set to that again.
//   Windows Dynamic Lighting   the standard, for devices with the HID "lamp array" page
//   AlienFX                    Alienware cases and Dell G series, controller 187C:0550 and 0551
//   VIA                        keyboards with open QMK firmware, such as Keychron
//   Stream Deck                brightness over USB; the old value comes from Elgato's own app
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Threading;
using Microsoft.Win32; using Microsoft.Win32.SafeHandles;

public class HidDevice {
  public string Path, Name; public int Vid, Pid, Page, Usage, In, Out, Feature;
  [StructLayout(LayoutKind.Sequential)] struct IF { public int size; public Guid g; public int f; public IntPtr r; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct DETAIL { public int size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 512)] public string path; }
  [StructLayout(LayoutKind.Sequential)] struct CAPS { public ushort Usage, Page, In, Out, Feat; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] rest; }
  [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
  [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
  [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
  [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out CAPS c);
  [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder s, int bytes);
  [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int n);
  [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] b, int n);
  [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
  [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
  [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);
  [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr d, ref Guid g, int i, ref IF o);
  [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref IF i, ref DETAIL d, int n, IntPtr r, IntPtr x);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint access, int share, IntPtr x, int create, uint flags, IntPtr t);

  public static List<HidDevice> All() {
    var o = new List<HidDevice>(); Guid g; HidD_GetHidGuid(out g); var h = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12); var i = new IF(); i.size = Marshal.SizeOf(i);
    for (int n = 0; SetupDiEnumDeviceInterfaces(h, IntPtr.Zero, ref g, n, ref i); n++) {
      var d = new DETAIL { size = IntPtr.Size == 8 ? 8 : 6 }; if (!SetupDiGetDeviceInterfaceDetail(h, ref i, ref d, Marshal.SizeOf(d), IntPtr.Zero, IntPtr.Zero)) continue;
      var m = System.Text.RegularExpressions.Regex.Match(d.path, "vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (!m.Success) continue;
      using (var f = CreateFile(d.path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) { IntPtr p; CAPS c; if (f.IsInvalid || !HidD_GetPreparsedData(f, out p)) continue; HidP_GetCaps(p, out c); HidD_FreePreparsedData(p);
        var s = new StringBuilder(128); HidD_GetProductString(f, s, 256);
        o.Add(new HidDevice { Path = d.path, Name = s.ToString().Trim(), Vid = Convert.ToInt32(m.Groups[1].Value, 16), Pid = Convert.ToInt32(m.Groups[2].Value, 16), Page = c.Page, Usage = c.Usage, In = c.In, Out = c.Out, Feature = c.Feat }); } }
    SetupDiDestroyDeviceInfoList(h); return o; }
  public SafeFileHandle Open(bool overlapped) { return CreateFile(Path, 0xC0000000, 3, IntPtr.Zero, 3, overlapped ? 0x40000000u : 0, IntPtr.Zero); }
  static byte[] Pad(byte[] b, int n) { var r = new byte[n]; Array.Copy(b, r, Math.Min(n, b.Length)); return r; }
  public bool Send(SafeFileHandle h, params byte[] b) { return HidD_SetOutputReport(h, Pad(b, Out), Out); }
  public bool SendFeature(SafeFileHandle h, params byte[] b) { return HidD_SetFeature(h, Pad(b, Feature), Feature); }
  public byte[] Answer(SafeFileHandle h) { var b = new byte[In]; return HidD_GetInputReport(h, b, In) ? b : null; }
  // Sends one report and waits for the reply that starts the same way.
  public byte[] Ask(int same, params byte[] b) {
    using (var h = Open(true)) { if (h.IsInvalid) return null; using (var f = new FileStream(h, FileAccess.ReadWrite, 1, true)) {
      var end = DateTime.UtcNow.AddMilliseconds(300); var r = new byte[In]; var w = Pad(b, Out); var read = f.BeginRead(r, 0, In, null, null); f.Write(w, 0, w.Length); f.Flush();
      while (true) { int left = (int)(end - DateTime.UtcNow).TotalMilliseconds; if (left <= 0 || !read.AsyncWaitHandle.WaitOne(left)) return null; f.EndRead(read); if (r[1] == 0xFF && r[2] == b[2]) return null;   /* "I do not know that" */ if (r.Take(same).SequenceEqual(w.Take(same))) return r; read = f.BeginRead(r, 0, In, null, null); } } } }
}

public class LightDevice {
  public string Id, Name, Part, Dark = "0";
  public Func<string> Get;         // what it is set to now, or null if that cannot be known; then it is left alone
  public Func<string, bool> Set;
}

public static class Lights {
  static List<LightDevice> known; static DateTime knownAt;
  public static List<LightDevice> All() {   // looked up again when older than a few seconds: things get unplugged
    lock (typeof(Lights)) { if (known == null || (DateTime.UtcNow - knownAt).TotalSeconds > 8) { known = Look(); knownAt = DateTime.UtcNow; } return known; } }
  static List<LightDevice> Look() {
    var hid = HidDevice.All(); var r = new List<LightDevice>();
    foreach (var make in new Func<List<HidDevice>, IEnumerable<LightDevice>>[] { WindowsLighting, AlienFx, Via, StreamDeck }) try { r.AddRange(make(hid)); } catch (Exception) { }   // one odd device must not hide the others
    return r; }

  // Windows applies this to every device that follows the standard.
  static IEnumerable<LightDevice> WindowsLighting(List<HidDevice> hid) {
    const string key = @"Software\Microsoft\Lighting"; if (!hid.Any(d => d.Page == 0x59)) yield break;
    yield return new LightDevice { Id = "windows-lighting", Name = "Windows Dynamic Lighting", Part = "lights",
      Get = () => { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k == null ? "100" : Convert.ToString(k.GetValue("Brightness", 100)); },
      Set = v => { using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue("Brightness", int.Parse(v), RegistryValueKind.DWord); return true; } }; }

  // The controller has its own "dim" layer over the colours and effects. Colours stay stored in it, so taking the layer away brings them back.
  // It cannot tell how much it is dimmed; "100" stands for its normal state, without a dim layer.
  static IEnumerable<LightDevice> AlienFx(List<HidDevice> hid) {
    foreach (var d in hid.Where(x => x.Vid == 0x187C && (x.Pid == 0x0550 || x.Pid == 0x0551) && x.Out == 34)) { var dev = d;
      yield return new LightDevice { Id = d.Path, Name = "Alienware case lights", Part = "lights", Get = () => Zones(dev) > 0 ? "100" : null,
        Set = v => { int zones = Zones(dev); if (zones == 0) return false; bool ok = true; using (var h = dev.Open(false)) { if (h.IsInvalid) return false;
          for (int from = 0; from < zones; from += 25) { int n = Math.Min(25, zones - from); ok &= dev.Send(h, new byte[] { 0, 3, 0x26, (byte)(100 - int.Parse(v)), 0, (byte)n }.Concat(Enumerable.Range(from, n).Select(z => (byte)z)).ToArray()); Thread.Sleep(60); var a = dev.Answer(h); ok &= a != null && a[1] == 3; } } return ok; } }; } }
  static int Zones(HidDevice d) { using (var h = d.Open(false)) { if (h.IsInvalid) return 0; for (int i = 0; i < 3; i++) { if (d.Send(h, 0, 3, 0x20, 2)) { Thread.Sleep(60); var a = d.Answer(h); if (a != null && a[1] == 3 && a[2] == 0x20 && a[3] == 2) return a[6]; } Thread.Sleep(100); } return 0; } }

  // Switches the light effect off and on again, without "save", so the keyboard's own memory is never written.
  // Not its brightness: keyboards round that a little lower every time it is set. Only the simple backlight has nothing else.
  static IEnumerable<LightDevice> Via(List<HidDevice> hid) {
    foreach (var d in hid.Where(x => x.Page == 0xFF60 && x.Usage == 0x61 && x.Out == 33 && x.In == 33)) { var dev = d; if (dev.Ask(2, 0, 1) == null) continue;   // a wireless receiver without its keyboard
      foreach (byte c in new byte[] { 3, 5, 2, 1 }) {   // colour per key, white per key, strip, simple backlight
        byte channel = c, what = (byte)(c == 1 ? 1 : 2); Func<string> get = () => { var a = dev.Ask(4, 0, 8, channel, what); return a == null ? null : a[4].ToString(); }; if (get() == null) continue;
        yield return new LightDevice { Id = d.Path + "#" + c + "." + what, Name = (d.Name == "" ? "Keyboard" : d.Name) + " lights", Part = "keyboard", Get = get, Set = v => { dev.Ask(5, 0, 7, channel, what, byte.Parse(v)); return get() == v; } }; break; } } }

  static IEnumerable<LightDevice> StreamDeck(List<HidDevice> hid) {
    foreach (var d in hid.Where(x => x.Vid == 0x0FD9 && x.Feature >= 17 && x.Pid != 0x0086)) { var dev = d; bool old = d.Feature == 17;   // the first models and the Mini
      yield return new LightDevice { Id = d.Path, Name = d.Name == "" ? "Stream Deck" : d.Name, Part = "streamdeck", Get = () => ElgatoBrightness(dev.Pid),
        Set = v => { byte p = byte.Parse(v); using (var h = dev.Open(false)) return !h.IsInvalid && (old ? dev.SendFeature(h, 5, 0x55, 0xAA, 0xD1, 1, p) : dev.SendFeature(h, 3, 8, p)); } }; } }
  // Elgato's app keeps its devices in a Qt data block: big-endian text, "@(1)[vendor/product/serial]", and later "map_dev_brightness" with a number.
  static string ElgatoBrightness(int pid) {
    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Elgato Systems GmbH\StreamDeck")) { var b = k == null ? null : k.GetValue("Devices") as byte[]; if (b == null) return null;
      var raw = new byte[b.Length / 2]; for (int i = 0; i < raw.Length; i++) raw[i] = b[2 * i];   // stored as one character per byte
      int at = Find(raw, "[" + 0x0FD9 + "/" + pid + "/", 0); if (at < 0) return null; int next = Find(raw, "@(1)[", at); string name = "map_dev_brightness"; int p = Find(raw, name, at); if (p < 0 || next > 0 && p > next) return null;
      p += name.Length * 2; if (p + 8 > raw.Length || raw[p + 3] != 2) return null; int v = raw[p + 4] << 24 | raw[p + 5] << 16 | raw[p + 6] << 8 | raw[p + 7];   // type 2 is a whole number
      return v >= 0 && v <= 100 ? v.ToString() : null; } }
  static int Find(byte[] raw, string s, int from) { var w = Encoding.BigEndianUnicode.GetBytes(s); for (int i = from; i + w.Length <= raw.Length; i++) { int j = 0; while (j < w.Length && raw[i + j] == w[j]) j++; if (j == w.Length) return i; } return -1; }
}
