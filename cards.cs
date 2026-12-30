// Cards: the pieces of information on the black covers. A card is a template (a bit of XAML with {{fields}}) plus its values.
// This file holds the data side: storing, updating, reading from files and commands, filling in templates. Drawing is in draw.cs.
// Cards never touch state.json, so nothing here can harm the saved brightness and sound.
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using System.Security.Cryptography; using System.Text; using System.Text.RegularExpressions; using System.Threading; using System.Web.Script.Serialization;

public class Card {
  public string Owner, Id, Component, Template, Screen = "auto";
  public Dictionary<string, string> Fields = new Dictionary<string, string>();
  public Dictionary<string, string> Given;                    // the fields someone set, without what a file or command filled in
  public List<double> History = new List<double>();          // every number "value" has had, for charts
  public string File, Match, Run, Dir; public double Every;   // where a live card gets its values
  public long Created, Updated;                               // UTC ticks
  public string Key { get { return Owner + "\n" + Id; } }
  public bool Alone { get { return Uses("time") || Uses("cpu") || Uses("memory") || Uses("gpu") || Uses("image") || Uses("limits"); } }   // changes without anyone updating it
  public bool Live { get { return File != null || Run != null; } }
  static readonly Regex fixedWidth = new Regex("\\s(Min)?Width=\"\\d{3,}"); public bool Fixed { get { return fixedWidth.IsMatch(Regex.Replace(Template, "<o:[^>]*>", "")); } }   // a card with a set width keeps it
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
    foreach (var f in Directory.GetFiles(Dir, "*.json")) try { var c = json.Deserialize<Card>(ReadText(f)); if (c != null && c.Template != null) { string t = Fresh(c.Component); if (t != null) c.Template = t; r.Add(c); } } catch (Exception) { }
    return r.OrderBy(c => c.Created).ToList(); }
  // Cards that were shown before an update get the new design too.
  static readonly Dictionary<string, string> designs = new Dictionary<string, string>();
  static string Fresh(string kind) { lock (designs) { string t; if (kind == null || designs.TryGetValue(kind, out t)) return kind == null ? null : designs[kind]; var p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "components", Path.GetFileName(kind) + ".xaml"); return designs[kind] = File.Exists(p) ? ReadText(p) : null; } }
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
  public static readonly string[] Own = { "percent", "rest", "shown", "limits", "limitsNote", "state", "left", "resets", "color", "points", "low", "high", "time", "date", "toneColor", "image", "cpu", "memory", "gpu", "item", "mark", "itemColor", "label", "number", "share", "shareRest" };
  public static string Tone(Card c) { string s; c.Fields.TryGetValue("tone", out s); return s == "good" ? "#5C8064" : s == "warn" ? "#937544" : s == "bad" ? "#96564F" : "#566880"; }
  public static bool Number(string s, out double n) { return double.TryParse((s ?? "").Trim().TrimEnd('%').Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && !double.IsNaN(n) && !double.IsInfinity(n); }
  static readonly Regex amount = new Regex(@"^\s*(.*?)\s*=\s*(-?[\d.,]+)\s*(\D*)$");   // label=12 min
  static IEnumerable<string> Split(string s) { return (s ?? "").Split('\n', '|').Select(x => x.Trim()).Where(x => x != ""); }
  public class Amount { public string Label, Number = ""; public double Share; }
  public static List<Amount> Amounts(string list, string max) {
    var l = Split(list).ToList(); double top = 0, q; foreach (var x in l) { var k = amount.Match(x); if (k.Success && Number(k.Groups[2].Value, out q)) top = Math.Max(top, Math.Abs(q)); } if (Number(max, out q) && q > 0) top = q; if (top == 0) top = 1;
    return l.Select(x => { var a = amount.Match(x); double z; if (!a.Success || !Number(a.Groups[2].Value, out z)) return new Amount { Label = x }; string unit = a.Groups[3].Value;
      return new Amount { Label = a.Groups[1].Value, Number = a.Groups[2].Value + (unit == "" || unit.StartsWith("%") ? "" : " ") + unit, Share = Math.Min(100, Math.Abs(z) / top * 100) }; }).ToList(); }
  // [x] done, [>] or [60%] doing now, [ ] to do, [!] failed. "Text (60%)" is the same as "[60%] Text".
  public class ListItem { public string Text, State; public double Percent; }
  static readonly Regex part = new Regex(@"^\[\s*>?\s*(\d+(?:[.,]\d+)?)\s*%\s*\]\s*(.*)$"), sign = new Regex(@"^\[(.?)\]\s*(.*)$"), tail = new Regex(@"^(.*\S)\s*\(\s*(\d+(?:[.,]\d+)?)\s*%\s*\)$");
  public static List<ListItem> Items(string list) { return Split(list).Select(x => { double p; var m = part.Match(x); if (m.Success && Number(m.Groups[1].Value, out p)) return Going(m.Groups[2].Value, p);
      m = sign.Match(x); string b = m.Success ? m.Groups[1].Value.ToLowerInvariant() : null, text = m.Success ? m.Groups[2].Value : x; if (b != "x" && b != "!") { var t = tail.Match(text); if (t.Success && Number(t.Groups[2].Value, out p)) return Going(t.Groups[1].Value, p); }
      return new ListItem { Text = text, State = b == "x" ? "done" : b == ">" ? "doing" : b == "!" ? "fail" : b == " " || b == "" ? "todo" : "plain" }; }).ToList(); }
  static ListItem Going(string text, double p) { p = Math.Max(0, Math.Min(100, p)); return new ListItem { Text = text, State = p >= 100 ? "done" : "now", Percent = p }; }
  static string N(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }

  public static string Value(Card c) { string s; return c.Fields.TryGetValue("value", out s) && s != null ? s.Trim() : ""; }

  // The finished XAML of a card. "pictures" is a folder for copies of images, because WPF keeps the original file open and never looks again.
  public static string Xaml(Card c, string pictures) {
    var v = new Dictionary<string, string>(c.Fields); double value, max; string s;
    v["time"] = DateTime.Now.ToString("HH:mm"); v["date"] = DateTime.Now.ToString("dddd d MMMM");
    v["toneColor"] = Tone(c);
    if (c.Uses("percent") || c.Uses("rest")) {
      c.Fields.TryGetValue("value", out s); if (!Number(string.IsNullOrEmpty(s) ? "0" : s, out value)) throw new Exception("value must be a number, not \"" + s + "\"");
      if (!c.Fields.TryGetValue("max", out s) || !Number(s, out max) || max <= 0 || (s = Value(c)).EndsWith("%")) max = 100;   // "32%" is a percent, whatever max says
      double p = Math.Max(0, Math.Min(100, value / max * 100)); v["percent"] = N(Math.Floor(p)); v["rest"] = N(100 - Math.Floor(p)); v["shown"] = N(Math.Floor(Math.Max(0, value / max * 100)));
      if (c.Uses("hide") && c.Fields.TryGetValue("hide", out s) && s != "") { if (s != "percent") throw new Exception("hide can only be percent, not \"" + s + "\""); v["shown"] = ""; } }   // more than 100% is shown as such: then value or max is wrong
    if (c.Uses("limits")) Limits.Add(v);
    if (c.Uses("points")) { var h = c.History.Count > 1 ? c.History : new List<double> { 0, 0 }; v["points"] = string.Join(" ", h.Select((y, i) => N(i) + "," + N(-y))); }
    if (c.History.Count > 0) { v["low"] = N(c.History.Min()); v["high"] = N(c.History.Max()); }
    if (c.Uses("cpu") || c.Uses("memory") || c.Uses("gpu")) Pc.Add(v, c.Uses("gpu"));
    if (c.Uses("image")) { c.Fields.TryGetValue("file", out s); var p = Path.Combine(c.Dir ?? "", s ?? ""); if (string.IsNullOrEmpty(s) || !File.Exists(p)) throw new Exception("there is no picture " + p);
      Directory.CreateDirectory(pictures); var copy = Path.Combine(pictures, "pic_" + (p.ToLowerInvariant() + File.GetLastWriteTimeUtc(p).Ticks).GetHashCode().ToString("x8") + Path.GetExtension(p)); if (!File.Exists(copy)) { File.Copy(p, copy); File.SetLastWriteTimeUtc(copy, DateTime.UtcNow); } v["image"] = copy; }
    var t = Regex.Replace(c.Template, @"<!--.*?-->", "", RegexOptions.Singleline);
    t = Regex.Replace(t, @"\{\{#each\s+(\w+)\}\}(.*?)\{\{/each\}\}", m => { string list; if (!v.TryGetValue(m.Groups[1].Value, out list) || list.Trim() == "") return "";
      if (m.Groups[1].Value == "limits") return string.Concat(list.Split('\n').Select(x => { var w = new Dictionary<string, string>(v); var k = x.Split('\t'); w["label"] = k[0]; w["left"] = k[1]; w["resets"] = k[2]; w["color"] = int.Parse(k[1]) <= 10 ? "#96564F" : int.Parse(k[1]) <= 25 ? "#937544" : "#747474"; return Blanks(m.Groups[2].Value, w); }));
      c.Fields.TryGetValue("max", out s); var items = Items(list);
      return string.Concat(Amounts(list, s).Select((a, i) => { var w = new Dictionary<string, string>(v); string b = items[i].State; w["label"] = a.Label; w["number"] = a.Number; w["share"] = N(a.Share); w["shareRest"] = N(100 - a.Share); w["state"] = b; w["percent"] = N(items[i].Percent);
        w["item"] = items[i].Text; w["mark"] = b == "done" ? "\u2713" : b == "doing" || b == "now" ? "\u25B8" : b == "fail" ? "!" : b == "todo" ? "\u25CB" : "\u2022"; w["itemColor"] = b == "done" ? "#5C5C5C" : b == "doing" || b == "now" ? "#A0A0A0" : b == "fail" ? "#96564F" : "#747474"; return Blanks(m.Groups[2].Value, w); })); }, RegexOptions.Singleline);
    return Blanks(t, v); }
  static string Blanks(string t, Dictionary<string, string> v) {
    t = Regex.Replace(t, @"\{\{#if\s+(\w+)\}\}(.*?)\{\{/if\}\}", m => { string x; return v.TryGetValue(m.Groups[1].Value, out x) && x != "" ? m.Groups[2].Value : ""; }, RegexOptions.Singleline);
    return Regex.Replace(t, @"(""?)\{\{(\w+)(?:\|([^}]*))?\}\}", m => { string x; if (!v.TryGetValue(m.Groups[2].Value, out x) || x == "") x = m.Groups[3].Value;
      x = Regex.Replace(x, @"[^\x09\x0A\x20-\uD7FF\uE000-\uFFFD\uD800-\uDFFF]", "");
      // In XAML a text that starts with { means something else, unless {} comes first.
      return m.Groups[1].Value + (m.Groups[1].Value != "" && x.StartsWith("{") ? "{}" : "") + System.Security.SecurityElement.Escape(x).Replace("\n", "&#10;").Replace("\t", "    "); }); }
}

// What is left of Claude's usage limits. T3 Code keeps the numbers in a file on this PC; only the four fields below are read, and nothing is sent or logged.
public static class Limits {
  public static string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".t3", "caches", "claudeAgent.json"); const string Needs = "Usage limits need T3 Code";
  class Window { public string id; public double? usedPercent; public string resetsAt; } class Usage { public string checkedAt; public List<Window> windows; } class Whole { public Usage usageLimits; }
  static bool Time(string s, out DateTime t) { return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind | DateTimeStyles.AllowWhiteSpaces, out t); }
  // One line for each limit: name, percent left, when it starts again. Null if there is nothing to show.
  static string Read(out DateTime at) {
    at = DateTime.MinValue; try { if (!System.IO.File.Exists(File)) return null; var u = new JavaScriptSerializer { MaxJsonLength = 20000000 }.Deserialize<Whole>(CardStore.ReadText(File)).usageLimits; if (!Time(u.checkedAt, out at)) return null; at = at.ToLocalTime();
      var r = new List<string>(); foreach (var w in u.windows) { if (w.id == null || w.usedPercent == null) continue; DateTime reset; bool has = Time(w.resetsAt, out reset); reset = reset.ToLocalTime(); bool over = has && reset <= DateTime.Now; int left = over ? 100 : (int)Math.Floor(Math.Max(0, Math.Min(100, 100 - w.usedPercent.Value)));
        string more = w.id.StartsWith("seven_day_") ? w.id.Substring(10).Replace('_', ' ') : null; if (more != null && left == 100) continue; string name = w.id == "five_hour" ? "5 h" : w.id == "seven_day" ? "Week" : more != null ? "Week " + more : null; if (name == null) continue;
        r.Add(name + "\t" + left + "\t" + (!has || over ? "" : "until " + reset.ToString((reset - DateTime.Now).TotalHours < 20 ? "HH:mm" : "ddd HH:mm"))); }
      return r.Count == 0 ? null : string.Join("\n", r); } catch (Exception) { return null; } }
  public static string Trouble() { DateTime t; return Read(out t) != null ? null : Needs + ": there " + (System.IO.File.Exists(File) ? "are no Claude limits in " : "is no ") + File; }
  public static void Add(Dictionary<string, string> v) { DateTime at; string l = Read(out at); if (l == null) v["limitsNote"] = Needs; else { v["limits"] = l; if ((DateTime.Now - at).TotalMinutes > 30) v["limitsNote"] = "checked " + at.ToString((DateTime.Now - at).TotalHours < 20 ? "HH:mm" : "ddd HH:mm"); } }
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
