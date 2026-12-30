// The commands apply and patch, and status --json: the whole state as JSON, in one shape. They check everything first and then use the same code as start and show.
using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Text; using System.Text.RegularExpressions; using System.Web.Script.Serialization;

static partial class Program {
  static readonly string[] StateKeys = { "hours", "atEnd", "dim", "keep", "only", "cards" }, CardKeys = { "kind", "screen", "run", "file", "match", "every", "dir" };
  static readonly string[] Ends = { "nothing", "lock", "shutdown" };
  static Exception Bad(string where, string why) { return new Exception(where + ": " + why + ". Nothing was changed."); }

  static Dictionary<string, object> ReadState(List<string> words, string verb) {
    if (words.Count != 1) throw new Exception("say which file, or - for standard input: overnight " + verb + " state.json"); string text;
    if (words[0] == "-") using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), true)) text = r.ReadToEnd();
    else { if (!File.Exists(words[0])) throw new Exception("there is no file " + Path.GetFullPath(words[0])); text = CardStore.ReadText(words[0]); }
    object o; try { o = new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(text.Trim('\uFEFF', ' ', '\r', '\n', '\t')); } catch (Exception e) { throw new Exception("this is not valid JSON: " + Regex.Replace(e.Message, @"(\(\d+\)).*$", "$1", RegexOptions.Singleline).TrimEnd('.') + ". Nothing was changed."); }
    var d = o as Dictionary<string, object>; if (d == null) throw new Exception("the JSON must be an object, { ... }. Nothing was changed."); return d; }

  static string Text(object v, string where) { if (v is Dictionary<string, object>) throw Bad(where, "must be a text or a number"); if (v is bool) return (bool)v ? "true" : "false"; var l = v as object[]; return l != null ? string.Join("\n", l.Select((x, i) => Text(x, where + "[" + i + "]"))) : Convert.ToString(v, CultureInfo.InvariantCulture); }
  static IEnumerable<string> FieldNames(Card c) { return Regex.Matches(c.Template, @"\{\{(?:#if\s+|#each\s+)?(\w+)").Cast<Match>().Select(m => m.Groups[1].Value).Concat(new[] { "value", "values", "add", "tone", "max", "lines", "file" }).Distinct().Where(f => IsField(c, f)); }
  static bool IsField(Card c, string f) { return f == "file" ? c.Uses("image") : f == "tone" ? c.Template.Contains("Tone") || c.Uses("toneColor") : f == "max" ? c.Uses("max") || c.Uses("percent") : f == "lines" ? c.Component == "log" : c.Takes(f) && !Fill.Own.Contains(f); }

  // One card of the JSON, made or changed in memory with the code of "show". old: the card with this name, if there is one.
  static Card FromJson(string who, string id, Dictionary<string, object> j, Card old, List<string> notes) {
    string at = "cards." + id; object x; string kind = j.TryGetValue("kind", out x) ? Text(x, at + ".kind") : old != null ? old.Component : id;
    if (!ComponentNames().Contains(kind)) throw Bad(at + (x != null ? ".kind" : ""), "\"" + kind + "\" is not a kind of card. Kinds: " + string.Join(", ", ComponentNames()) + (x != null ? "" : ". For another name, give the kind too: \"kind\": \"list\""));
    if (old != null && old.Component != kind) old = null; var words = new List<string> { kind }; var o = new Dictionary<string, string> { { "--id", id } }; var gone = new List<string>(); var probe = new Card { Component = kind, Template = Template(kind) };
    foreach (var f in j) { if (f.Key == "kind") continue; string place = at + "." + f.Key; bool option = CardKeys.Contains(f.Key) && !(f.Key == "file" && probe.Uses("image"));
      if (!option && !IsField(probe, f.Key)) throw Bad(place, "there is no such field. A " + kind + " has: " + string.Join(", ", FieldNames(probe).Concat(CardKeys).Distinct()));
      if (f.Value == null) { gone.Add(f.Key); continue; } string v = Text(f.Value, place); if (!option) { words.Add(f.Key + "=" + v); continue; } if (f.Key == "dir") { if (!Directory.Exists(v)) throw Bad(place, "there is no folder " + v); continue; } if (v == "") throw Bad(place, "is empty; use null to remove it"); o["--" + f.Key] = v; }
    string was = Environment.CurrentDirectory; try {
      if (j.TryGetValue("dir", out x) && x != null) Environment.CurrentDirectory = Text(x, at); else if (old != null && old.Dir != null && Directory.Exists(old.Dir)) Environment.CurrentDirectory = old.Dir;
      foreach (var g in gone.Where(CardKeys.Contains)) if (old != null) { if (g == "run") old.Run = null; else if (g == "file") old.File = null; else if (g == "match") old.Match = null; else if (g == "every") old.Every = 0; else if (g == "screen") old.Screen = "auto"; }
      if (old == null) { old = MakeCard(who, words, o, notes); if (old.Uses("limits") && Limits.Trouble() != null) throw new Exception(Limits.Trouble()); } else { foreach (var g in gone) { old.Fields.Remove(g); if (old.Given != null) old.Given.Remove(g); } o.Remove("--id"); Change(old, words.Skip(1), o, notes, false); }
      return old; } catch (Exception e) { throw e.Message.EndsWith("Nothing was changed.") ? e : Bad(at, e.Message.TrimEnd('.')); } finally { Environment.CurrentDirectory = was; } }

  static Dictionary<string, string> Told(Card c) { return c.Live && c.Given != null ? c.Given : c.Fields; }
  static bool Same(Card a, Card b) { var x = Told(a); var y = Told(b); return a.Component == b.Component && a.Screen == b.Screen && a.Run == b.Run && a.File == b.File && a.Match == b.Match && a.Every == b.Every && (!a.Live && !a.Uses("image") || a.Dir == b.Dir) && x.Count == y.Count && x.All(f => { string v; return y.TryGetValue(f.Key, out v) && v == f.Value; }); }

  static int ApplyState(string who, List<string> words, bool patch, bool dry) {
    string verb = patch ? "patch" : "apply"; var j = ReadState(words, verb); var notes = new List<string>(); var done = new List<string>(); object x; string wrong;
    foreach (var k in j.Keys) if (!StateKeys.Contains(k)) throw Bad(k, "there is no such key. Keys: " + string.Join(", ", StateKeys));
    double hours = 10; bool hasHours = j.TryGetValue("hours", out x); if (hasHours && (x is string || !Fill.Number(Text(x, "hours"), out hours) || !(hours > 0 && hours <= 48))) throw Bad("hours", "must be a number more than 0 and at most 48");
    string end = null; bool hasEnd = j.TryGetValue("atEnd", out x); if (hasEnd) { end = x == null ? "nothing" : Text(x, "atEnd"); if (!Ends.Contains(end)) throw Bad("atEnd", "\"" + end + "\" is not possible. Values: " + string.Join(", ", Ends)); if (end == "nothing") end = null; }
    bool dim = new CardStore(store).Settings().Dim, hasDim = j.TryGetValue("dim", out x); if (hasDim) { if (!(x is bool)) throw Bad("dim", "must be true or false"); dim = (bool)x; }
    if (j.ContainsKey("keep") && j.ContainsKey("only")) throw Bad("only", "choose keep or only, not both"); var parts = Engine.Parts.Except(new CardStore(store).Settings().Skip).ToList(); bool hasParts = false;
    foreach (var k in new[] { "keep", "only" }) if (j.TryGetValue(k, out x)) { hasParts = true; var l = PartList(Text(x, k).Replace("\n", ","), out wrong); if (wrong != null) throw Bad(k, wrong); if (k == "only" && l.Count == 0) throw Bad(k, "say at least one part: " + string.Join(", ", Engine.Parts)); parts = k == "only" ? l : Engine.Parts.Except(l).Except(new CardStore(store).Settings().Skip).ToList(); }
    if (!parts.Contains("cover")) dim = true; if (parts.Count == 0) throw Bad("keep", "nothing is left to do");
    Dictionary<string, object> want = null; if (j.TryGetValue("cards", out x)) { want = x as Dictionary<string, object>; if (want == null) throw Bad("cards", "must be an object with a name for each card, such as {\"clock\": {}}"); foreach (var c in want) if (!(c.Value is Dictionary<string, object>) && !(c.Value == null && patch)) throw Bad("cards." + c.Key, "must be an object, { ... }" + (patch ? ", or null to remove the card" : "")); }

    string ses = eng.Hw.Session(); Func<State, Hold> mine = s => { Hold q; return s.Holds.TryGetValue(who, out q) && q.Session == ses && q.UntilUtcTicks > DateTime.UtcNow.Ticks ? q : null; }; var state = store.Load(); var h = mine(state); bool fresh = h == null;
    if (fresh && patch) throw new Exception(Short(who) + " has not started overnight, so there is nothing to change. Use overnight apply to begin. Nothing was changed.");
    if (!fresh && (hasDim && dim != (state.Mode == "dim") || hasParts && !Engine.Parts.All(p => state.Has(p) == parts.Contains(p)))) notes.Add("dim, keep and only count when the dark mode begins. It keeps what it was started with.");
    long until = DateTime.UtcNow.AddHours(hours).Ticks; bool newHours = !fresh && hasHours && Math.Abs(new TimeSpan(until - h.UntilUtcTicks).TotalMinutes) > 5, newEnd = hasEnd && (fresh ? end != null : end != h.AtEnd);
    var cards = new CardStore(store); int code = 0;
    cards.Locked(() => {
      var now = cards.All().Where(c => c.Owner == who).ToList(); var save = new List<Card>(); var remove = new List<Card>();
      if (want != null) {
        foreach (var w in want) { var old = now.FirstOrDefault(c => c.Id == w.Key); if (w.Value == null) { if (old == null) throw Bad("cards." + w.Key, "you show no such card. Yours: " + (now.Count == 0 ? "none" : string.Join(", ", now.Select(c => c.Id)))); remove.Add(old); done.Add("removed " + w.Key); continue; }
          var c1 = FromJson(who, w.Key, (Dictionary<string, object>)w.Value, patch ? cards.Get(who, w.Key) : null, notes); if (old != null) { c1.Created = old.Created; if (Same(old, c1) && !(patch && c1.History.Count != old.History.Count)) continue; } save.Add(c1); done.Add((old == null ? "added " : "changed ") + w.Key); }
        if (!patch) foreach (var c in now.Where(c => !want.ContainsKey(c.Id))) { remove.Add(c); done.Add("removed " + c.Id); }
        if (now.Except(remove).Count(c => !save.Any(q => q.Id == c.Id)) + save.Count > 8) throw Bad("cards", "at most 8 cards");
        for (int i = 0; i < save.Count; i++) if (!now.Any(c => c.Id == save[i].Id)) save[i].Created = DateTime.UtcNow.Ticks + i; }
      if (newHours) done.Add("hours"); if (newEnd) done.Add("atEnd"); if (fresh) done.Insert(0, "started"); if (dry) return 0;
      if (fresh) { code = Start(who, hours, dim ? "dim" : null, parts); if (code != 0) return 0; }
      if (newHours || newEnd) store.Locked(() => { var s = store.Load(); Hold q; if (s.Holds.TryGetValue(who, out q)) { if (newHours) q.UntilUtcTicks = until; if (newEnd) q.AtEnd = end; store.Save(s); } return 0; });
      remove.ForEach(cards.Remove); save.ForEach(cards.Save); return 0; });
    if (!fresh && !dry && done.Count > 0 && (!state.On || !store.IsHeld("cover.lock"))) notes.Add("Overnight is off right now, so nobody sees this.");
    if (!dry && done.Count > 0 && want != null) try { var all = ScreensNow(); foreach (var p in PlanAll(cards.All(), all)) notes.AddRange(LayoutNotes(p.Key, p.Value)); } catch (Exception e) { store.Log("layout notes: " + e.Message); }
    Console.WriteLine(done.Count == 0 ? "Nothing to change." : (dry ? "Would do: " : "Done: ") + string.Join(", ", done) + "."); foreach (var n in notes.Distinct()) Console.WriteLine("Note: " + n); return code; }

  // The caller's own part of the state, in the shape that apply reads.
  static int StatusJson(string who) {
    var s = store.Load(); Hold h; var r = new Dictionary<string, object>();
    if (s.Holds.TryGetValue(who, out h) && h.Session == eng.Hw.Session() && h.UntilUtcTicks > DateTime.UtcNow.Ticks) {
      r["hours"] = Math.Round(new TimeSpan(h.UntilUtcTicks - DateTime.UtcNow.Ticks).TotalHours, 2); r["atEnd"] = h.AtEnd ?? "nothing"; r["dim"] = s.Mode == "dim"; r["keep"] = Engine.Parts.Where(p => !s.Has(p)).ToList(); var l = new Dictionary<string, object>(); r["cards"] = l;
      foreach (var c in new CardStore(store).All().Where(c => c.Owner == who)) { var d = new Dictionary<string, object>(); l[c.Id] = d; if (c.Id != c.Component) d["kind"] = c.Component; if (c.Screen != "auto") d["screen"] = c.Screen; foreach (var f in Told(c)) d[f.Key] = f.Value;
        if (c.Run != null) d["run"] = c.Run; if (c.File != null) d["file"] = c.File; if (c.Match != null) d["match"] = c.Match; if (c.Live) d["every"] = c.Every; if (c.Live || c.Uses("image")) d["dir"] = c.Dir; } }
    Console.WriteLine(Indent(new JavaScriptSerializer { MaxJsonLength = 20000000 }.Serialize(r))); return 0; }
  static string Indent(string t) { var o = new StringBuilder(); int deep = 0; bool quoted = false; for (int i = 0; i < t.Length; i++) { char c = t[i]; if (c == '\\' && quoted) { string u = t.Substring(i, 2); if (u == "\\u") { o.Append("<>&'".IndexOf((char)Convert.ToInt32(t.Substring(i + 2, 4), 16)) >= 0 ? ((char)Convert.ToInt32(t.Substring(i + 2, 4), 16)).ToString() : t.Substring(i, 6)); i += 5; } else { o.Append(u); i++; } continue; }
      if (c == '"') quoted = !quoted; if (quoted || "{}[],:".IndexOf(c) < 0) { o.Append(c); continue; } if (c == ':') { o.Append(": "); continue; }
      if (c == '[' || c == ']') { o.Append(c); continue; } if (c == '{') { if (t[i + 1] == '}') { o.Append("{}"); i++; continue; } deep++; o.Append("{\n" + new string(' ', deep * 2)); } else if (c == '}') { deep--; o.Append("\n" + new string(' ', deep * 2) + "}"); } else o.Append(t[i + 1] == '"' && !InList(t, i) ? ",\n" + new string(' ', deep * 2) : ", "); }
    return o.ToString(); }
  static bool InList(string t, int at) { bool q = false; int d = 0; for (int i = 0; i < at; i++) { if (t[i] == '\\' && q) { i++; continue; } if (t[i] == '"') q = !q; else if (!q && t[i] == '[') d++; else if (!q && t[i] == ']') d--; } return d > 0; }
}
