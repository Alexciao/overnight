// The commands for cards: show, set, hide, preview, components.
using System; using System.Collections.Generic; using System.Drawing; using System.Globalization; using System.IO; using System.Linq; using System.Text.RegularExpressions; using System.Threading;

static partial class Program {
  static readonly string[] CardVerbs = { "show", "set", "hide", "preview", "components", "settings" };
  static readonly string[] CardOptions = { "--id", "--at", "--screen", "--width", "--scale", "--order", "--file", "--match", "--run", "--every", "--out" };
  const string CardHelp = @"Cards show something on the dark screens while the mode is on.

  overnight show COMPONENT [field=value ...]    show a card, or replace the one with that id
  overnight set ID [field=value ...]            change only these fields
  overnight hide ID | --all
  overnight components                          every component with its fields and an example
  overnight preview [COMPONENT field=value ...] make a picture of how it looks and print its path

  --id ID        name of the card, if it should not be the component's name
  --for NAME     whose card it is, the same name as in start; it goes away when that one stops
  --at PLACE     bottom (default), top, center, left, right, top-left, top-right, bottom-left,
                 bottom-right, or a point on the screen like 30%,70%
  --screen N     primary (default), 1, 2, ... or all
  --width N  --scale N  --order N    size (--scale 1.5 is half as large again), and place in
                                     a stack (low is higher up)

  overnight settings scale=2         size of all cards, kept for next time; 2 if never changed

Cards that keep themselves up to date:
  --file FILE    show the end of this file, or with --match a value from it
  --run COMMAND  run this (as in cmd) and show what it prints; JSON fills several fields
  --match REGEX  use the last match; (...) is the value, (?<note>...) fills the field note
  --every N      seconds between looks (5 for a file, 15 for a command, at least 2)

  overnight show progress title=Render --file render.log --match ""(\d+)%""

COMPONENT can also be your own .xaml file; see components\README.md.";

  static readonly string ComponentDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "components");
  static int SettingsCommand(List<string> words) {
    var cards = new CardStore(store); var s = cards.Settings();
    foreach (var w in words) { var m = Regex.Match(w.ToLowerInvariant(), @"^(\w+)=(.+)$"); string k = m.Groups[1].Value, v = m.Groups[2].Value; double n;
      if (k == "scale" && Fill.Number(v, out n) && n >= 0.3 && n <= 8) s.Scale = n;
      else if (Engine.Parts.Contains(k) && (v == "on" || v == "off")) { s.Skip.Remove(k); if (v == "off") s.Skip.Add(k); }
      else throw new Exception("\"" + w + "\" is not a setting. There are scale=2 (0.3 to 8) and, with on or off: " + string.Join(", ", Engine.Parts)); }
    if (words.Count > 0) { cards.Save(s); Draw.Scale = s.Scale; } Console.WriteLine("scale=" + s.Scale.ToString(CultureInfo.InvariantCulture)); foreach (var p in Engine.Parts) Console.WriteLine(p + "=" + (s.Skip.Contains(p) ? "off" : "on")); return 0; }
  static string Where(Card c) { return (c.Screen == "all" ? "all screens" : "screen " + c.Screen) + ", " + c.At; }
  static void DropCards(IEnumerable<string> keep) { try { new CardStore(store).KeepOnly(new HashSet<string>(keep)); } catch (Exception e) { store.Log("removing cards: " + e.Message); } }

  static string Template(string name) {
    string p = name.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(name) : Regex.IsMatch(name, @"^[\w-]+$") ? Path.Combine(ComponentDir, name + ".xaml") : null;
    if (p == null || !File.Exists(p)) throw new Exception("there is no component \"" + name + "\". There are: " + string.Join(", ", ComponentNames()) + ", or give the path of a .xaml file");
    return CardStore.ReadText(p); }
  static IEnumerable<string> ComponentNames() { return Directory.Exists(ComponentDir) ? Directory.GetFiles(ComponentDir, "*.xaml").Select(Path.GetFileNameWithoutExtension) : new string[0]; }

  static int Components() {
    foreach (var n in ComponentNames()) { var m = Regex.Match(CardStore.ReadText(Path.Combine(ComponentDir, n + ".xaml")), @"^\s*<!--(.*?)-->", RegexOptions.Singleline); Console.WriteLine(n + "\n  " + (m.Success ? m.Groups[1].Value.Trim().Replace("\r", "").Replace("\n", "\n  ") : "(no description)")); }
    Console.WriteLine("\nScreens: " + string.Join(", ", Places.Now(fake).Select(s => s.Number + " = " + s.W + "x" + s.H + (s.Number == 1 ? " (primary)" : "")))); return 0; }

  static double Num(Dictionary<string, string> o, string k, double min, double max) { double n; if (!Fill.Number(o[k], out n) || n < min || n > max) throw new Exception(k + " must be a number from " + min + " to " + max); return n; }
  static Dictionary<string, string> Fields(Card c, IEnumerable<string> words, bool set) {
    var r = new Dictionary<string, string>();
    foreach (var w in words) { var m = Regex.Match(w, @"^([A-Za-z]\w*)=(.*)$", RegexOptions.Singleline); string k = m.Success ? m.Groups[1].Value : (set ? new[] { "value", "text", "title" } : new[] { "text", "title", "value" }).FirstOrDefault(x => c.Uses(x) && !r.ContainsKey(x)); if (k == null) throw new Exception("write \"" + w + "\" as field=value");
      r[k] = m.Success ? m.Groups[2].Value : w; if (k == "text" || k == "add") r[k] = r[k].Replace("\\n", "\n"); }
    return r; }
  static void Options(Card c, Dictionary<string, string> o) {
    if (o.ContainsKey("--at")) { var at = o["--at"].ToLowerInvariant().Replace("middle", "center").Replace(" ", ""); if (!Draw.Places.Contains(at) && !Regex.IsMatch(at, @"^\d{1,3}(\.\d+)?%,\d{1,3}(\.\d+)?%$")) throw new Exception("--at must be one of " + string.Join(", ", Draw.Places) + ", or a point like 30%,70%"); c.At = at; }
    if (o.ContainsKey("--screen")) { var s = o["--screen"].ToLowerInvariant(); var all = Places.Now(fake); if (s != "all" && s != "primary" && !all.Any(x => x.Number.ToString() == s)) throw new Exception("there is no screen " + s + "; there are " + string.Join(", ", all.Select(x => x.Number + " (" + x.W + "x" + x.H + ")"))); c.Screen = s; }
    if (o.ContainsKey("--width")) c.Width = Num(o, "--width", 40, 4000); if (o.ContainsKey("--scale")) c.Scale = Num(o, "--scale", 0.3, 6); if (o.ContainsKey("--order")) c.Order = (int)Num(o, "--order", -1000, 1000);
    if (o.ContainsKey("--file") && o.ContainsKey("--run")) throw new Exception("choose --file or --run, not both");
    if (o.ContainsKey("--file")) { if (c.Uses("image")) c.Fields["file"] = o["--file"]; else { c.File = o["--file"]; c.Run = null; } } if (o.ContainsKey("--run")) { c.Run = o["--run"]; c.File = null; }
    if (o.ContainsKey("--match")) { try { new Regex(o["--match"]); } catch (ArgumentException e) { throw new Exception("--match is not a valid regex: " + e.Message); } c.Match = o["--match"]; }
    if (o.ContainsKey("--every")) c.Every = Num(o, "--every", 2, 86400); else if (c.Every == 0) c.Every = c.Run != null ? 15 : 5;
    if (c.Match != null && !c.Live) throw new Exception("--match needs --file or --run"); }

  // Makes the card and draws it once, so a mistake comes back to whoever made it and never reaches the screen.
  static Card MakeCard(string owner, List<string> words, Dictionary<string, string> o, List<string> notes) {
    if (words.Count == 0) throw new Exception("say which component to show: " + string.Join(", ", ComponentNames()));
    string name = Path.GetFileNameWithoutExtension(words[0]); var c = new Card { Owner = owner, Component = name, Id = o.ContainsKey("--id") ? o["--id"] : name, Template = Template(words[0]), Dir = Environment.CurrentDirectory, Created = DateTime.UtcNow.Ticks };
    Change(c, words.Skip(1), o, notes, false); return c; }
  static void Change(Card c, IEnumerable<string> words, Dictionary<string, string> o, List<string> notes, bool set) {
    var v = Fields(c, words, set); foreach (var k in v.Keys) if (!c.Uses(k) && !new[] { "tone", "max", "lines", "file" }.Contains(k) && !(k == "add" && c.Uses("text")) && !(k == "values" && c.Uses("points")) && !(k == "value" && c.Uses("percent"))) notes.Add(c.Component + " does not use the field " + k + ".");
    if (set && (o.ContainsKey("--file") || o.ContainsKey("--run"))) c.Dir = Environment.CurrentDirectory;
    CardStore.Apply(c, v, DateTime.UtcNow); Options(c, o);
    if (c.Live && (!set || o.ContainsKey("--file") || o.ContainsKey("--run") || o.ContainsKey("--match"))) try { DateTime when; CardStore.Apply(c, Source.Read(c, out when), when); } catch (Exception e) { notes.Add("No value yet: " + e.Message + ". It keeps trying."); }
    var place = Draw.ScreensOf(c, Places.Now(fake)).FirstOrDefault() ?? Places.Now(fake)[0]; Draw.Make(c, place, Draw.Full(c, store.At("frames"))); }

  static int ShowCard(string verb, string who, List<string> words, Dictionary<string, string> o) {
    if (o.ContainsKey("--out")) throw new Exception("--out belongs to preview");
    var cards = new CardStore(store); var notes = new List<string>(); var s = store.Load(); string ses = eng.Hw.Session(); Hold h;
    if (!s.Holds.TryGetValue(who, out h) || h.Session != ses || h.UntilUtcTicks <= DateTime.UtcNow.Ticks) throw new Exception("\"" + who + "\" has not started the mode. Use the same --for name as in start, or try the card with preview");
    Card c;
    if (verb == "show") { c = MakeCard(who, words, o, notes); cards.Locked(() => { var others = cards.All().Where(x => x.Owner == who && x.Id != c.Id).ToList(); if (others.Count >= 8) throw new Exception("you already show 8 cards; hide one first"); int busy = others.Concat(new[] { c }).Count(x => !x.Uses("time")); if (busy > 3) notes.Add("You now show " + busy + " cards. Up to 3 stay easy to read."); cards.Save(c); return 0; }); }
    else { if (words.Count == 0) throw new Exception("say which card to change"); c = null; cards.Locked(() => { c = cards.Get(who, words[0]); if (c == null) throw new Exception("there is no card \"" + words[0] + "\" for \"" + who + "\"; make it with show"); Change(c, words.Skip(1), o, notes, true); cards.Save(c); return 0; }); }
    bool on = s.On && store.IsHeld("cover.lock"); var hidden = Draw.ScreensOf(c, Places.Now(fake)).Where(p => { SavedScreen x; return p.Id != null && s.Screens.TryGetValue(p.Id, out x) && x.Off; }).ToList();
    if (!on) notes.Add("The mode is off right now, so nobody sees this."); else if (!s.Has("cover")) notes.Add("The screens are not covered this time, so nobody sees the card."); else if (hidden.Count > 0) notes.Add("Screen " + string.Join(", ", hidden.Select(p => p.Number)) + " is turned off, so nobody sees the card there. Use another screen, or start with --dim.");
    Console.WriteLine((verb == "show" ? "Showing " : "Changed ") + c.Id + " (" + Where(c) + ")."); foreach (var n in notes) Console.WriteLine("Note: " + n); return 0; }

  static int HideCard(string who, List<string> words, bool all) {
    if (all == (words.Count > 0)) throw new Exception("say which card to hide, or --all"); var cards = new CardStore(store);
    int n = cards.Locked(() => { var gone = cards.All().Where(c => (who == null ? all || c.Owner == "you" : c.Owner == who) && (all || words.Contains(c.Id))).ToList(); gone.ForEach(cards.Remove); return gone.Count; });
    Console.WriteLine(n == 1 ? "1 card hidden." : n + " cards hidden."); return 0; }

  static int Preview(List<string> words, Dictionary<string, string> o) {
    var notes = new List<string>(); var list = words.Count > 0 ? new List<Card> { MakeCard("preview", words, o, notes) } : CardStore.WithoutDoubles(new CardStore(store).All()); if (list.Count == 0) throw new Exception("no cards are shown; name a component to try one");
    var all = Places.Now(fake); var pics = new List<Draw.Picture>();
    foreach (var c in list) foreach (var s in Draw.ScreensOf(c, all)) pics.Add(Draw.Make(c, s, Draw.Full(c, store.At("frames"))));
    var placed = Draw.Place(pics); if (placed.Count < pics.Count) notes.Add((pics.Count - placed.Count) + " cards do not fit in their place.");
    for (int i = 0; i < placed.Count; i++) for (int j = 0; j < i; j++) { var a = placed[i].Value; var b2 = placed[j].Value; if (new Rectangle(a.X, a.Y, a.W, a.H).IntersectsWith(new Rectangle(b2.X, b2.Y, b2.W, b2.H))) notes.Add(placed[j].Key.Card.Id + " and " + placed[i].Key.Card.Id + " overlap."); }
    foreach (var g in placed.GroupBy(p => p.Key.Screen.Number)) { var s = g.First().Key.Screen; string file = o.ContainsKey("--out") ? Path.GetFullPath(o["--out"]) : store.At("preview.png"); if (placed.Select(p => p.Key.Screen.Number).Distinct().Count() > 1) file = Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + "-" + s.Number + ".png");
      using (var b = new Bitmap(s.W, s.H)) { using (var d = Graphics.FromImage(b)) { d.Clear(Color.Black); foreach (var p in g) using (var i = Image.FromStream(new MemoryStream(p.Key.Data))) d.DrawImage(i, p.Value.X - s.X, p.Value.Y - s.Y, p.Value.W, p.Value.H); } b.Save(file); } Console.WriteLine("Screen " + s.Number + ": " + file); }
    foreach (var n in notes) Console.WriteLine("Note: " + n); return 0; }

  static int PanelMain(string id) {
    using (var one = store.WaitHold("panel.lock", 3000)) { if (one == null) return 1; string ses = eng.Hw.Session();
      new Panel(store, id, () => Places.Now(fake), () => new HashSet<string>(store.Load().Holds.Where(h => h.Value.Session == ses && h.Value.UntilUtcTicks > DateTime.UtcNow.Ticks).Select(h => h.Key)), () => { var s = store.Watch(); return s.On && s.Run == id && store.IsHeld("cover.lock"); }).Loop(); return 0; } }
}
