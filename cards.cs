// Cards: the pieces of information on the black covers. A card is a template (a bit of XAML with {{fields}}) plus its values.
// This file holds the data side: storing, updating, reading from files and commands, filling in templates. Drawing is in draw.cs.
// Cards never touch state.json, so nothing here can harm the saved brightness and sound.
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using System.Security.Cryptography; using System.Text; using System.Text.RegularExpressions; using System.Threading; using System.Web.Script.Serialization;

public class Card {
  public string Owner, Id, Component, Template, Screen = "auto";
  public Dictionary<string, string> Fields = new Dictionary<string, string>();
  public List<double> History = new List<double>();          // every number "value" has had, for charts
  public string File, Match, Run, Dir; public double Every;   // where a live card gets its values
  public long Created, Updated;                               // UTC ticks
  public string Key { get { return Owner + "\n" + Id; } }
  public bool Alone { get { return Uses("time") || Uses("cpu") || Uses("memory") || Uses("gpu") || Uses("image"); } }   // changes without anyone updating it
  public bool Live { get { return File != null || Run != null; } }
  // Takes also counts fields that reach the card under another name.
  public bool Takes(string field) { return Uses(field) || field == "add" && Uses("text") || field == "values" && Uses("points") || field == "value" && Uses("percent"); }
  public bool Uses(string field) { return Regex.IsMatch(Template, @"\{\{(#if\s+|#each\s+)?" + Regex.Escape(field) + @"(\||\}\})"); }
}

// Size: how large cards may grow (1 is large enough to read from a bed). Skip: parts that start leaves alone unless asked. Dim: never turn a screen off.
public class Settings { public double Size = 2; public bool Dim; public List<string> Skip = new List<string>(); }

public class CardStore {
  readonly Store store; public readonly string Dir; static JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 20000000 };
  public CardStore(Store s) { store = s; Dir = s.At("cards"); }
  public T Locked<T>(Func<T> f) { using (var l = store.WaitHold("cards.lock", 15000)) { if (l == null) throw new Exception("the cards are locked by another command"); return f(); } }
  string PathOf(string key) { using (var h = SHA1.Create()) return Path.Combine(Dir, BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(key)), 0, 8).Replace("-", "").ToLowerInvariant() + ".json"); }
  public Settings Settings() { try { var p = store.At("settings.json"); if (File.Exists(p)) { var s = json.Deserialize<Settings>(ReadText(p)); if (s != null && s.Size >= 0.2 && s.Size <= 5) return s; } } catch (Exception) { } return new Settings(); }
  public void Save(Settings s) { WriteText(store.At("settings.json"), json.Serialize(s)); foreach (var c in All().Take(1)) Locked(() => { Save(c); return 0; }); }   // saving a card again makes the screens redraw
  public long Stamp() { return Directory.Exists(Dir) ? Directory.GetLastWriteTimeUtc(Dir).Ticks : 0; }   // changes with every card that is saved or removed
  public bool Any() { return Directory.Exists(Dir) && Directory.EnumerateFiles(Dir, "*.json").Any(); }
  public List<Card> All() {
    var r = new List<Card>(); if (!Directory.Exists(Dir)) return r;
    foreach (var f in Directory.GetFiles(Dir, "*.json")) try { var c = json.Deserialize<Card>(ReadText(f)); if (c != null && c.Template != null) r.Add(c); } catch (Exception) { }
    return r.OrderBy(c => c.Created).ToList(); }
  public Card Get(string owner, string id) { return All().FirstOrDefault(c => c.Owner == owner && c.Id == id); }
  public void Save(Card c) { Directory.CreateDirectory(Dir); WriteText(PathOf(c.Key), json.Serialize(c)); }
  public void Remove(Card c) { try { File.Delete(PathOf(c.Key)); } catch (IOException) { } }
  // Cards of an agent that has stopped or died go away.
  public void KeepOnly(ICollection<string> owners) { if (Any()) Locked(() => { foreach (var c in All()) if (!owners.Contains(c.Owner)) Remove(c); return 0; }); }

  public static string ReadText(string p) { for (int i = 0; ; i++) try { using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd(); } catch (IOException e) { if (i > 5 || e is FileNotFoundException) throw; Thread.Sleep(20); } }
  public static void WriteText(string p, string text) { var tmp = p + "." + Process.GetCurrentProcess().Id + ".tmp"; File.WriteAllText(tmp, text, new UTF8Encoding(false));
    for (int i = 0; ; i++) try { if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p); return; } catch (Exception e) { if (i > 40 || !(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(25); } }

  // Puts new values in a card. "add" is special: it adds one line to "text".
  public static void Apply(Card c, Dictionary<string, string> v, DateTime when) {
    foreach (var x in v) {
      if (x.Key == "add") { string old; c.Fields.TryGetValue("text", out old); var lines = ((string.IsNullOrEmpty(old) ? "" : old + "\n") + x.Value).Split('\n'); c.Fields["text"] = string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 100))); }
      else c.Fields[x.Key] = x.Value.Length > 8000 ? x.Value.Substring(x.Value.Length - 8000) : x.Value;
      if (x.Key == "values") { c.History.Clear(); foreach (var w in Regex.Split(x.Value, @"[\s|,;]+")) { double q; if (Fill.Number(w, out q)) c.History.Add(q); } if (c.History.Count > 240) c.History.RemoveRange(0, c.History.Count - 240); if (c.History.Count > 0) c.Fields["value"] = c.History.Last().ToString(CultureInfo.InvariantCulture); }
      double n; if (x.Key == "value" && Fill.Number(x.Value, out n)) { c.History.Add(n); if (c.History.Count > 240) c.History.RemoveAt(0); } }
    c.Updated = when.Ticks; }
}

public static class Source {
  // Asks the card's file or command for new values.
  public static Dictionary<string, string> Read(Card c, out DateTime when) {
    string text; when = DateTime.UtcNow;
    if (c.File != null) { var p = Path.Combine(c.Dir ?? "", c.File); if (!File.Exists(p)) throw new Exception("there is no file " + p); when = File.GetLastWriteTimeUtc(p); text = Tail(p); }
    else text = Output(c.Run, c.Dir);
    text = Regex.Replace(text, @"\x1b\[[0-9;?]*[A-Za-z]", "").Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd();   // no terminal colours; tools that redraw one line use a bare \r
    var r = new Dictionary<string, string>(); string main = c.Uses("value") || c.Uses("percent") ? "value" : "text";
    if (c.Match != null) { var m = Regex.Matches(text, c.Match, RegexOptions.Multiline); if (m.Count == 0) throw new Exception("nothing matches \"" + c.Match + "\" yet"); var last = m[m.Count - 1];
      // (?<name>...) fills the field "name"; a plain (...) fills the main one.
      var rx = new Regex(c.Match); foreach (var g in rx.GetGroupNames()) { int no; if (!int.TryParse(g, out no) && last.Groups[g].Success) r[g] = last.Groups[g].Value; }
      bool plain = rx.GetGroupNames().Contains("1"); Func<Match, string> value = x => plain ? x.Groups["1"].Value : r.ContainsKey(main) ? x.Groups[main].Value : x.Value; if (plain || r.Count == 0) r[main] = value(last);
      if (c.File != null && c.Uses("points") && r.ContainsKey(main)) { r.Remove(main); r["values"] = string.Join(" ", m.Cast<Match>().Skip(Math.Max(0, m.Count - 240)).Select(value)); }   // a chart shows what the file already holds
      return r; }
    if (c.Run != null && text.TrimStart().StartsWith("{")) try { foreach (var x in new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text)) { var list = x.Value as IEnumerable; r[x.Key] = x.Value == null ? "" : x.Value is string || list == null ? Convert.ToString(x.Value, CultureInfo.InvariantCulture) : string.Join("\n", list.Cast<object>()); } return r; } catch (ArgumentException) { }
    if (main == "text") { int n = 8; string l; if (c.Fields.TryGetValue("lines", out l)) int.TryParse(l, out n); var all = text.Split('\n').Where(x => x.Trim() != "").ToList(); text = string.Join("\n", all.Skip(Math.Max(0, all.Count - Math.Max(1, n)))); }
    else text = text.Split('\n').Last().Trim();
    r[main] = text; return r; }
  static string Tail(string p) { using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { long from = Math.Max(0, f.Length - 65536); f.Seek(from, SeekOrigin.Begin); using (var r = new StreamReader(f, Encoding.UTF8, true)) return r.ReadToEnd(); } }
  static string Output(string command, string dir) {
    var o = new StringBuilder(); var err = new StringBuilder();
    using (var p = new Process { StartInfo = new ProcessStartInfo("cmd.exe", "/d /s /c \"" + command + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = dir != null && Directory.Exists(dir) ? dir : "" } }) {
      p.OutputDataReceived += (x, e) => { if (e.Data != null && o.Length < 200000) lock (o) o.Append(e.Data + "\n"); }; p.ErrorDataReceived += (x, e) => { if (e.Data != null && err.Length < 2000) lock (err) err.Append(e.Data + " "); };
      p.Start(); p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
      if (!p.WaitForExit(20000)) { try { using (var k = Process.Start(new ProcessStartInfo("taskkill.exe", "/T /F /PID " + p.Id) { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(5000); } catch { } throw new Exception("the command took longer than 20 seconds"); }
      p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("the command failed with exit code " + p.ExitCode + ": " + err.ToString().Trim());
      lock (o) return o.ToString(); } }
}

public static class Fill {
  public static readonly string[] Own = { "percent", "rest", "points", "low", "high", "time", "date", "toneColor", "image", "cpu", "memory", "gpu", "item", "mark", "itemColor", "label", "number", "share", "shareRest" };
  public static string Tone(Card c) { string s; c.Fields.TryGetValue("tone", out s); return s == "good" ? "#7FB58A" : s == "warn" ? "#D0A45C" : s == "bad" ? "#D07A72" : "#7C9CC4"; }
  public static bool Number(string s, out double n) { return double.TryParse((s ?? "").Trim().TrimEnd('%').Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && !double.IsNaN(n) && !double.IsInfinity(n); }
  static readonly Regex Amount = new Regex(@"^\s*(.*?)\s*=\s*(-?[\d.,]+)\s*(\D*)$");   // label=12 min
  static string N(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }

  // The finished XAML of a card. "pictures" is a folder for copies of images, because WPF keeps the original file open and never looks again.
  public static string Xaml(Card c, string pictures) {
    var v = new Dictionary<string, string>(c.Fields); double value, max; string s;
    v["time"] = DateTime.Now.ToString("HH:mm"); v["date"] = DateTime.Now.ToString("dddd d MMMM");
    v["toneColor"] = Tone(c);
    if (c.Uses("percent") || c.Uses("rest")) {
      c.Fields.TryGetValue("value", out s); if (!Number(string.IsNullOrEmpty(s) ? "0" : s, out value)) throw new Exception("value must be a number, not \"" + s + "\"");
      if (!c.Fields.TryGetValue("max", out s) || !Number(s, out max) || max <= 0) max = 100;
      double p = Math.Max(0, Math.Min(100, value / max * 100)); v["percent"] = N(Math.Floor(p)); v["rest"] = N(100 - Math.Floor(p)); }
    if (c.Uses("points")) { var h = c.History.Count > 1 ? c.History : new List<double> { 0, 0 }; v["points"] = string.Join(" ", h.Select((y, i) => N(i) + "," + N(-y))); }
    if (c.History.Count > 0) { v["low"] = N(c.History.Min()); v["high"] = N(c.History.Max()); }
    if (c.Uses("cpu") || c.Uses("memory") || c.Uses("gpu")) Pc.Add(v, c.Uses("gpu"));
    if (c.Uses("image")) { c.Fields.TryGetValue("file", out s); var p = Path.Combine(c.Dir ?? "", s ?? ""); if (string.IsNullOrEmpty(s) || !File.Exists(p)) throw new Exception("there is no picture " + p);
      Directory.CreateDirectory(pictures); var copy = Path.Combine(pictures, "pic_" + (p.ToLowerInvariant() + File.GetLastWriteTimeUtc(p).Ticks).GetHashCode().ToString("x8") + Path.GetExtension(p)); if (!File.Exists(copy)) { File.Copy(p, copy); File.SetLastWriteTimeUtc(copy, DateTime.UtcNow); } v["image"] = copy; }
    var t = Regex.Replace(c.Template, @"<!--.*?-->", "", RegexOptions.Singleline);
    t = Regex.Replace(t, @"\{\{#each\s+(\w+)\}\}(.*?)\{\{/each\}\}", m => { string list; if (!v.TryGetValue(m.Groups[1].Value, out list) || list.Trim() == "") return "";
      double top = list.Split('\n', '|').Select(x => { double q; var k = Amount.Match(x); return k.Success && Number(k.Groups[2].Value, out q) ? Math.Abs(q) : 0; }).Max(); if (c.Fields.TryGetValue("max", out s) && Number(s, out max) && max > 0) top = max; if (top == 0) top = 1;
      return string.Concat(list.Split('\n', '|').Select(x => x.Trim()).Where(x => x != "").Select(x => { var w = new Dictionary<string, string>(v); var k = Regex.Match(x, @"^\[(.)\]\s*(.*)$"); string b = k.Success ? k.Groups[1].Value.ToLowerInvariant() : "";
        var a = Amount.Match(x); double z; if (a.Success && Number(a.Groups[2].Value, out z)) { double share = Math.Min(100, Math.Abs(z) / top * 100); w["label"] = a.Groups[1].Value; w["number"] = a.Groups[2].Value + (a.Groups[3].Value == "" || a.Groups[3].Value.StartsWith("%") ? "" : " ") + a.Groups[3].Value; w["share"] = N(share); w["shareRest"] = N(100 - share); } else { w["label"] = x; w["share"] = "0"; w["shareRest"] = "100"; }
        w["item"] = k.Success ? k.Groups[2].Value : x; w["mark"] = b == "x" ? "\u2713" : b == ">" ? "\u25B8" : b == "!" ? "!" : b == " " ? "\u25CB" : "\u2022"; w["itemColor"] = b == "x" ? "#7A7A7A" : b == ">" ? "#D8D8D8" : b == "!" ? "#D07A72" : "#A0A0A0"; return Blanks(m.Groups[2].Value, w); })); }, RegexOptions.Singleline);
    return Blanks(t, v); }
  static string Blanks(string t, Dictionary<string, string> v) {
    t = Regex.Replace(t, @"\{\{#if\s+(\w+)\}\}(.*?)\{\{/if\}\}", m => { string x; return v.TryGetValue(m.Groups[1].Value, out x) && x != "" ? m.Groups[2].Value : ""; }, RegexOptions.Singleline);
    return Regex.Replace(t, @"(""?)\{\{(\w+)(?:\|([^}]*))?\}\}", m => { string x; if (!v.TryGetValue(m.Groups[2].Value, out x) || x == "") x = m.Groups[3].Value;
      x = Regex.Replace(x, @"[^\x09\x0A\x20-\uD7FF\uE000-\uFFFD\uD800-\uDFFF]", "");
      // In XAML a text that starts with { means something else, unless {} comes first.
      return m.Groups[1].Value + (m.Groups[1].Value != "" && x.StartsWith("{") ? "{}" : "") + System.Security.SecurityElement.Escape(x).Replace("\n", "&#10;").Replace("\t", "    "); }); }
}

// Processor, memory and graphics card, for the "pc" card.
public static class Pc {
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
  [StructLayout(LayoutKind.Sequential)] class MEM { public uint size = 64, load; public ulong a, b, c, d, e, f, g; }
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEM m);
  static long i0, t0; static DateTime at; static string cpu = "", mem = "", gpu = "";
  public static void Add(Dictionary<string, string> v, bool withGpu) {
    if ((DateTime.UtcNow - at).TotalSeconds > 5) { long i, k, u; if (t0 == 0) { GetSystemTimes(out i0, out k, out u); t0 = k + u; Thread.Sleep(250); }
      GetSystemTimes(out i, out k, out u); if (k + u > t0) cpu = Math.Round(100.0 * (1 - (double)(i - i0) / (k + u - t0))) + "%"; i0 = i; t0 = k + u; var m = new MEM(); if (GlobalMemoryStatusEx(m)) mem = m.load + "%";
      if (withGpu) try { using (var p = Process.Start(new ProcessStartInfo("nvidia-smi.exe", "--query-gpu=utilization.gpu --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) if (p.WaitForExit(3000)) gpu = p.StandardOutput.ReadLine().Trim() + "%"; else p.Kill(); } catch { gpu = ""; }
      at = DateTime.UtcNow; }
    v["cpu"] = cpu; v["memory"] = mem; v["gpu"] = gpu; }
}
