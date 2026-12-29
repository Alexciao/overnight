// The commands show, hide, preview, cards and settings.
using System; using System.Collections.Generic; using System.Drawing; using System.Globalization; using System.IO; using System.Linq; using System.Text.RegularExpressions; using System.Threading;

static partial class Program {
  static readonly string ComponentDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "components");
  static int SettingsCommand(List<string> words) {
    var cards = new CardStore(store); var s = cards.Settings();
    for (int i = words.Count - 1; i > 0; i--) if (Engine.Parts.Contains(words[i].ToLowerInvariant())) { words[i - 1] += "," + words[i]; words.RemoveAt(i); }   // PowerShell takes a,b apart
    foreach (var w in words) { var m = Regex.Match(w.ToLowerInvariant(), @"^(\w+)=(.*)$"); string k = m.Groups[1].Value, v = m.Groups[2].Value.Trim(), wrong; double n;
      if (k == "size" && Fill.Number(v, out n) && n >= 0.2 && n <= 5) s.Size = n;
      else if (k == "dim" && (v == "on" || v == "off")) s.Dim = v == "on";
      else if (k == "keep") { s.Skip = PartList(v == "none" || v == "nothing" ? "" : v, out wrong); if (wrong != null) throw new Exception(wrong); }
      else throw new Exception("\"" + w + "\" is not a setting. There are keep=PARTS, dim=on or off, and size=0.2 to 5. More: overnight help settings"); }
    if (words.Count > 0) cards.Save(s);
    Console.WriteLine("keep=" + string.Join(",", s.Skip) + "\ndim=" + (s.Dim ? "on" : "off") + "\nsize=" + s.Size.ToString(CultureInfo.InvariantCulture)); return 0; }
  static List<ScreenPlace> ScreensNow() { var s = store.Load(); var all = Places.Now(fake); foreach (var p in all) { SavedScreen x; p.Off = s.On && p.Id != null && s.Screens.TryGetValue(p.Id, out x) && x.Off; } return all; }
  static string Where(Card c) { string s = c.Screen == "all" ? "all screens" : "screen " + (c.Screen == "auto" || c.Screen == "primary" ? Draw.ScreensOf(c, ScreensNow()).First().Number.ToString() : c.Screen); return s + (c.At == "auto" ? "" : ", " + c.At) + (c.Pin ? ", pinned" : ""); }
  static void DropCards(IEnumerable<string> keep) { try { new CardStore(store).KeepOnly(new HashSet<string>(keep)); } catch (Exception e) { store.Log("removing cards: " + e.Message); } }

  static string Template(string name) {
    string p = name.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(name) : Regex.IsMatch(name, @"^[\w-]+$") ? Path.Combine(ComponentDir, name + ".xaml") : null;
    if (p == null || !File.Exists(p)) throw new Exception("there is no card \"" + name + "\"." + Guess(name, ComponentNames()) + " The kinds are " + string.Join(", ", ComponentNames()) + ", or give a .xaml file");
    return CardStore.ReadText(p); }
  static IEnumerable<string> ComponentNames() { return Directory.Exists(ComponentDir) ? Directory.GetFiles(ComponentDir, "*.xaml").Select(Path.GetFileNameWithoutExtension) : new string[0]; }

  static string About(string n) { var m = Regex.Match(CardStore.ReadText(Path.Combine(ComponentDir, n + ".xaml")), @"^\s*<!--(.*?)-->", RegexOptions.Singleline); return m.Success ? m.Groups[1].Value.Trim().Replace("\r", "") : "(no description)"; }
  static int ListCards() {
    Console.WriteLine("Kinds of cards"); foreach (var n in ComponentNames()) Console.WriteLine("  " + n.PadRight(10) + " " + Regex.Match(About(n), @"^.*?[.:](?=\s|$)|^.*").Value.TrimEnd(':', '.'));
    Console.WriteLine("\nFields and an example of one: overnight help progress\nPlace, size and cards that update themselves: overnight help show");
    Console.WriteLine("\nScreens"); foreach (var s in ScreensNow()) Console.WriteLine("  " + s.Number + "  " + s.W + "x" + s.H + (s.Number == 1 ? ", the main one" : "") + (s.Off ? ", turned off now" : ""));
    var l = new CardStore(store).All(); if (l.Count > 0) Console.WriteLine("\nShown now"); foreach (var c in l) Console.WriteLine("  " + c.Id.PadRight(12) + Where(c) + ", by " + Short(c.Owner)); return 0; }

  static double Num(Dictionary<string, string> o, string k, double min, double max) { double n; if (!Fill.Number(o[k], out n) || n < min || n > max) throw new Exception(k + " must be a number from " + min + " to " + max); return n; }
  static Dictionary<string, string> Fields(Card c, IEnumerable<string> words, bool live) {
    var r = new Dictionary<string, string>(); double n; const string named = @"^([A-Za-z]\w*)=(.*)$"; var given = new HashSet<string>(words.Select(w => Regex.Match(w, named, RegexOptions.Singleline).Groups[1].Value)); if (live) given.Add("text");   // a file or command fills the text itself
    foreach (var w in words) { var m = Regex.Match(w, named, RegexOptions.Singleline); string k = m.Groups[1].Value; bool isField = m.Success && (c.Takes(k) || !(w.Contains("|") && c.Takes("items")));
      // Without a name: a number is the value, a list the items, a picture the file, and anything else the title or text.
      if (!isField) k = c.Uses("image") && !r.ContainsKey("file") && File.Exists(Path.Combine(Environment.CurrentDirectory, w)) ? "file" : c.Takes("items") && w.Contains("|") ? "items" : Fill.Number(w, out n) && c.Takes("value") && !r.ContainsKey("value") ? "value" : new[] { "text", "title", "items" }.FirstOrDefault(x => c.Takes(x) && !r.ContainsKey(x) && !given.Contains(x));
      if (k == null) throw new Exception("write \"" + w + "\" as field=value; the fields are in: overnight help " + c.Component);
      r[k] = isField ? m.Groups[2].Value : w; if (k == "text" || k == "add" || k == "items") r[k] = r[k].Replace("\\n", "\n"); }
    return r; }
  static void Options(Card c, Dictionary<string, string> o) {
    if (o.ContainsKey("--at")) { var at = o["--at"].ToLowerInvariant().Replace("middle", "center").Replace(", ", ",").Replace(' ', '-'); if (at != "auto" && !Layouts.Places.Contains(at) && !Regex.IsMatch(at, @"^\d{1,3}(\.\d+)?%,\d{1,3}(\.\d+)?%$")) throw new Exception("--at must be auto, " + string.Join(", ", Layouts.Places) + ", or a point like 30%,70%"); c.At = at; if (at == "auto") c.Pin = false; }
    if (o.ContainsKey("--pin")) c.Pin = true;
    if (o.ContainsKey("--screen")) { var s = o["--screen"].ToLowerInvariant(); var all = Places.Now(fake); if (s != "all" && s != "auto" && s != "primary" && !all.Any(x => x.Number.ToString() == s)) throw new Exception("there is no screen " + s + "; there are " + string.Join(", ", all.Select(x => x.Number + " (" + x.W + "x" + x.H + ")"))); c.Screen = s; }
    if (o.ContainsKey("--width")) c.Width = Num(o, "--width", 40, 1600); if (o.ContainsKey("--size")) c.Scale = Num(o, "--size", 0.3, 6); if (o.ContainsKey("--order")) c.Order = (int)Num(o, "--order", -1000, 1000);
    if (o.ContainsKey("--file") && o.ContainsKey("--run")) throw new Exception("choose --file or --run, not both");
    if (o.ContainsKey("--file")) { if (c.Uses("image")) c.Fields["file"] = o["--file"]; else { c.File = o["--file"]; c.Run = null; } } if (o.ContainsKey("--run")) { c.Run = o["--run"]; c.File = null; }
    if (o.ContainsKey("--match")) { try { new Regex(o["--match"]); } catch (ArgumentException e) { throw new Exception("--match is not a valid regex: " + e.Message); } c.Match = o["--match"]; }
    if (o.ContainsKey("--every")) c.Every = Num(o, "--every", 2, 86400); else if (c.Every == 0) c.Every = c.Run != null ? 15 : 5;
    if (c.Match != null && !c.Live) throw new Exception("--match needs --file or --run"); }

  // Makes the card and measures it once, so a mistake comes back to whoever made it and never reaches the screen.
  static Card MakeCard(string owner, List<string> words, Dictionary<string, string> o, List<string> notes) {
    string name = Path.GetFileNameWithoutExtension(words[0]); var c = new Card { Owner = owner, Component = name, Id = o.ContainsKey("--id") ? o["--id"] : name, Template = Template(words[0]), Dir = Environment.CurrentDirectory, Created = DateTime.UtcNow.Ticks };
    Change(c, words.Skip(1), o, notes, true); return c; }
  static void Change(Card c, IEnumerable<string> words, Dictionary<string, string> o, List<string> notes, bool fresh) {
    var v = Fields(c, words, c.Live || o.ContainsKey("--file") || o.ContainsKey("--run")); foreach (var k in v.Keys) if (!c.Takes(k) && !new[] { "tone", "max", "lines", "file" }.Contains(k)) notes.Add("The card " + c.Component + " has no field " + k + ". See: overnight help " + c.Component);
    bool source = o.ContainsKey("--file") || o.ContainsKey("--run"); if (source || v.ContainsKey("file")) c.Dir = Environment.CurrentDirectory;
    CardStore.Apply(c, v, DateTime.UtcNow); Options(c, o);
    if (c.Live && (fresh || source || o.ContainsKey("--match"))) try { DateTime when; CardStore.Apply(c, Source.Read(c, out when), when); } catch (Exception e) { notes.Add("No value yet: " + e.Message + ". It keeps trying."); }
    Draw.Natural(Draw.Full(c, store.At("frames")), c); }

  // Lays out what is on the screens, the same way as the process that draws them.
  static Dictionary<ScreenPlace, Plan> PlanAll(List<Card> cards, List<ScreenPlace> all, Dictionary<string, string> xaml) {
    double size = new CardStore(store).Settings().Size; var r = new Dictionary<ScreenPlace, Plan>(); var natural = new Dictionary<string, Box[]>();
    foreach (var c in cards) try { natural[c.Key] = Draw.Natural(xaml[c.Key] = Draw.Full(c, store.At("frames")), c); } catch (Exception) { }
    foreach (var s in all) r[s] = Layouts.Solve(s, Draw.On(s, cards, all).Where(c => natural.ContainsKey(c.Key)).Select(c => new Item { Card = c, Natural = natural[c.Key] }).ToList(), size, null);
    return r; }
  static IEnumerable<string> LayoutNotes(ScreenPlace s, Plan p) {
    foreach (var x in p.LeftOut) yield return "There is no room for " + x.Card.Id + " on screen " + s.Number + ", so it is not shown. Hide another card, or use another screen.";
    var pins = p.Shown.Where(i => i.Card.Pin).ToList(); for (int a = 0; a < pins.Count; a++) for (int b = 0; b < a; b++) if (pins[a].At.Hits(pins[b].At, 0)) yield return pins[b].Card.Id + " and " + pins[a].Card.Id + " overlap, because both are pinned."; }

  static int ShowCard(string who, List<string> words, Dictionary<string, string> o) {
    if (words.Count == 0) throw new Exception("say which card to show: " + string.Join(", ", ComponentNames()));
    var cards = new CardStore(store); var notes = new List<string>(); var s = store.Load(); string ses = eng.Hw.Session(); Hold h;
    if (!s.Holds.TryGetValue(who, out h) || h.Session != ses || h.UntilUtcTicks <= DateTime.UtcNow.Ticks) throw new Exception(Short(who) + " has not started overnight, so there is nothing to show a card on. Run overnight start" + (o.ContainsKey("--as") ? " with the same --as" : "") + ", or try the card with overnight preview");
    // The name of a card that is there already changes it; anything else is a kind, and makes one.
    Card c = null; bool made = false; string id = o.ContainsKey("--id") ? o["--id"] : Path.GetFileNameWithoutExtension(words[0]), kind = Path.GetFileNameWithoutExtension(words[0]); bool path = words[0].EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);
    cards.Locked(() => { c = cards.Get(who, id); if (c != null && (c.Component == kind || id == kind && !path)) { if (path) c.Template = Template(words[0]); Change(c, words.Skip(1), o, notes, false); }
      else { c = MakeCard(who, words, o, notes); made = true; var others = cards.All().Where(x => x.Owner == who && x.Id != c.Id).ToList(); if (others.Count >= 8) throw new Exception("you already show 8 cards; hide one first"); int busy = others.Concat(new[] { c }).Count(x => !x.Uses("time")); if (busy > 3) notes.Add("You now show " + busy + " cards. Fewer cards are larger and easier to read."); }
      cards.Save(c); return 0; });
    var all = ScreensNow(); var on = Draw.ScreensOf(c, all).ToList();
    if (!s.On || !store.IsHeld("cover.lock")) notes.Add("Overnight is off right now, so nobody sees this."); else if (!s.Has("cover")) notes.Add("The screens are not covered this time, so nobody sees the card."); else if (on.Any(p => p.Off)) notes.Add("Screen " + string.Join(", ", on.Where(p => p.Off).Select(p => p.Number)) + " is turned off, so nobody sees the card there." + (all.Any(p => !p.Off) ? " Use --screen " + all.First(p => !p.Off).Number + "." : ""));
    if (made || o.Count > 0) try { foreach (var p in PlanAll(cards.All(), all, new Dictionary<string, string>())) if (on.Contains(p.Key)) notes.AddRange(LayoutNotes(p.Key, p.Value)); } catch (Exception e) { store.Log("layout notes: " + e.Message); }
    Console.WriteLine((made ? "Showing " : "Changed ") + c.Id + " (" + Where(c) + ")."); foreach (var n in notes) Console.WriteLine("Note: " + n); return 0; }

  static int HideCard(string who, List<string> words, bool all) {
    if (all == (words.Count > 0)) throw new Exception("say which card to hide, or --all"); var cards = new CardStore(store); List<Card> mine = null, gone = null;
    cards.Locked(() => { mine = cards.All().Where(c => who == null ? all || c.Owner == "you" : c.Owner == who).ToList(); gone = mine.Where(c => all || words.Contains(c.Id)).ToList(); gone.ForEach(cards.Remove); return 0; });
    var missing = words.Where(w => !gone.Any(c => c.Id == w)).ToList(); Console.WriteLine(gone.Count == 0 ? "No card hidden." : "Hidden: " + string.Join(", ", gone.Select(c => c.Id)) + ".");
    if (missing.Count > 0) Console.WriteLine("Note: you show no card " + string.Join(", ", missing) + "." + (mine.Count > gone.Count ? " Yours are " + string.Join(", ", mine.Except(gone).Select(c => c.Id)) + "." : "")); return 0; }

  static int Preview(List<string> words, Dictionary<string, string> o) {
    var notes = new List<string>(); var list = words.Count > 0 ? new List<Card> { MakeCard("preview", words, o, notes) } : new CardStore(store).All(); if (list.Count == 0) throw new Exception("no cards are shown; name one to try, for example: overnight preview clock");
    var all = ScreensNow(); var xaml = new Dictionary<string, string>(); var plans = PlanAll(list, all, xaml).Where(p => p.Value.Shown.Count + p.Value.LeftOut.Count > 0).ToList();
    foreach (var g in plans) { var s = g.Key; string file = o.ContainsKey("--out") ? Path.GetFullPath(o["--out"]) : store.At("preview.png"); if (plans.Count > 1) file = Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + "-" + s.Number + ".png");
      using (var b = new Bitmap(s.W, s.H)) { using (var d = Graphics.FromImage(b)) { d.Clear(Color.Black); foreach (var x in g.Value.Shown) { int w, h; using (var i = Image.FromStream(new MemoryStream(Draw.Png(xaml[x.Card.Key], x, out w, out h)))) d.DrawImage(i, (int)x.At.X, (int)x.At.Y, w, h); } } b.Save(file); }
      Console.WriteLine("Screen " + s.Number + ": " + file); notes.AddRange(LayoutNotes(s, g.Value)); if (s.Off) notes.Add("Screen " + s.Number + " is turned off now."); }
    foreach (var n in notes) Console.WriteLine("Note: " + n); return 0; }

  static int PanelMain(string id) {
    using (var one = store.WaitHold("panel.lock", 3000)) { if (one == null) return 1; string ses = eng.Hw.Session();
      new Panel(store, id, ScreensNow, () => new HashSet<string>(store.Load().Holds.Where(h => h.Value.Session == ses && h.Value.UntilUtcTicks > DateTime.UtcNow.Ticks).Select(h => h.Key)), () => { var s = store.Watch(); return s.On && s.Run == id && store.IsHeld("cover.lock"); }).Loop(); return 0; } }
}
