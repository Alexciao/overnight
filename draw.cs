// Turns cards into pictures. Where they go is decided in layout.cs. Runs in its own process (_panel), so a bad card can never break the cover.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Text; using System.Text.RegularExpressions; using System.Threading; using System.Web.Script.Serialization;
using Overnight.Parts; using System.Windows; using System.Windows.Markup; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading;

public class ScreenPlace { public int Number, X, Y, W, H; public string Id; public bool Off; }   // Off: nobody can see it
public class Placed { public string File; public int X, Y, W, H; }
public class Layout { public string Run; public List<Placed> Items = new List<Placed>(); }

public static class Draw {
  // What every card gets around it. Colours are soft on purpose: someone may sleep next to this.
  const string Head = @"<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:o='clr-namespace:Overnight.Parts;assembly={1}' Background='Black' Padding='4' TextOptions.TextFormattingMode='Ideal' Typography.NumeralAlignment='Tabular' TextBlock.TextAlignment='Center'>
<Border.Resources>
  <SolidColorBrush x:Key='Text' Color='#C4C4C4'/><SolidColorBrush x:Key='Quiet' Color='#9A9A9A'/><SolidColorBrush x:Key='Track' Color='#2C2C2C'/><SolidColorBrush x:Key='Tone' Color='{0}'/>
  <Style TargetType='TextBlock'><Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='20'/><Setter Property='Foreground' Value='#C4C4C4'/><Setter Property='TextWrapping' Value='Wrap'/></Style>
  <Style x:Key='Big' TargetType='TextBlock' BasedOn='{{StaticResource {{x:Type TextBlock}}}}'><Setter Property='FontSize' Value='28'/><Setter Property='Foreground' Value='#D8D8D8'/></Style>
  <Style x:Key='Small' TargetType='TextBlock' BasedOn='{{StaticResource {{x:Type TextBlock}}}}'><Setter Property='FontSize' Value='18'/><Setter Property='Foreground' Value='#9A9A9A'/></Style>
  <Style x:Key='Mono' TargetType='TextBlock' BasedOn='{{StaticResource {{x:Type TextBlock}}}}'><Setter Property='FontFamily' Value='Cascadia Mono, Consolas'/><Setter Property='FontSize' Value='15'/><Setter Property='Foreground' Value='#A0A0A0'/><Setter Property='TextAlignment' Value='Left'/></Style>
</Border.Resources><StackPanel>";

  public static string Full(Card c, string pictures) {
    string body = Fill.Xaml(c, pictures);
    // Old news says so, so nobody trusts the numbers of an agent that got stuck.
    var age = DateTime.UtcNow - new DateTime(c.Updated, DateTimeKind.Utc); 
    string foot = !c.Alone && age.TotalMinutes > Math.Max(10, c.Every / 20) ? "<TextBlock Style='{StaticResource Small}' FontSize='16' Margin='0,6,0,0' Text='updated " + new DateTime(c.Updated, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm") + "'/>" : "";
    return string.Format(Head, Fill.Tone(c), typeof(Draw).Assembly.GetName().Name) + body + foot + "</StackPanel></Border>"; }

  // A finished card that can be measured and drawn in several shapes.
  public class Look : IMeasured {
    readonly FrameworkElement root; readonly Shaped part;
    public Look(string xaml) {
      RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
      try { root = (FrameworkElement)XamlReader.Parse(xaml); } catch (XamlParseException x) { throw new Exception("the card's drawing is wrong: " + (x.InnerException ?? x).Message); } catch (System.Xml.XmlException x) { throw new Exception("the card's drawing is wrong: " + x.Message); }
      HideEmpty(root); part = Find(root); Size(new Shape { Cols = 1, Width = 760 }); }
    static Shaped Find(DependencyObject o) { if (o is Shaped) return (Shaped)o; foreach (var x in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { var f = Find(x); if (f != null) return f; } return null; }
    public int Count { get { return part == null ? 1 : part.Count; } } public int Rest { get { return part == null ? 0 : part.Rest; } } public int Going { get { return part == null ? 0 : part.Going; } }
    public int Pages(Shape s) { return part == null ? 1 : part.Pages(s); }
    public Box Size(Shape s) {
      if (part != null) { part.Shape = s; for (DependencyObject o = part; o != null; o = LogicalTreeHelper.GetParent(o)) if (o is UIElement) ((UIElement)o).InvalidateMeasure(); root.Width = s.Exact ? s.Width : double.NaN; root.MaxWidth = double.PositiveInfinity; }
      else { root.Width = s.Exact ? s.Width : double.NaN; root.MaxWidth = s.Width; }
      root.Measure(new Size(6000, 6000)); return new Box(0, 0, Math.Max(1, root.DesiredSize.Width), Math.Max(1, root.DesiredSize.Height)); }
    public byte[] Png(Shape s, double k, int page, out int w, out int h) {
      if (part != null) part.Page = page; var n = Size(s); if (part != null) part.InvalidateVisual(); root.Arrange(new Rect(0, 0, n.W, n.H)); root.UpdateLayout(); w = Math.Max(1, (int)Math.Ceiling(n.W * k)); h = Math.Max(1, (int)Math.Ceiling(n.H * k));
      var b = new RenderTargetBitmap(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32); b.Render(root);
      var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); var o = new MemoryStream(); p.Save(o);
      Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.Background); return o.ToArray(); } }

  // An unused field should not leave a gap.
  static void HideEmpty(DependencyObject o) { var t = o as System.Windows.Controls.TextBlock; if (t != null && new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text.Trim() == "") t.Visibility = Visibility.Collapsed; foreach (var x in LogicalTreeHelper.GetChildren(o)) if (x is DependencyObject) HideEmpty((DependencyObject)x); }

  // "auto" is the main screen, or the first one that is not turned off.
  public static IEnumerable<ScreenPlace> ScreensOf(Card c, List<ScreenPlace> all) { if (c.Screen == "all") return all; int n; if (c.Screen == "auto") return all.OrderBy(s => s.Off).Take(1); int.TryParse(c.Screen, out n); return all.Where(s => s.Number == n); }
  // The cards on one screen. Two agents that both show the time: once is enough.
  public static List<Card> On(ScreenPlace s, List<Card> cards, List<ScreenPlace> all) { return cards.Where(c => ScreensOf(c, all).Contains(s)).GroupBy(c => c.Alone && !c.Live && c.Fields.Count == 0 ? c.Template : c.Key).Select(g => g.First()).ToList(); }
}

// The process behind the cards while the mode is on.
public class Panel {
  readonly Store store; readonly CardStore cards; readonly string run, frames; readonly Func<List<ScreenPlace>> screens; readonly Func<HashSet<string>> working; readonly Func<bool> on;
  class Seen { public string Xaml; public Draw.Look Look; } class Picture { public string Sign, File; public int W, H; }
  readonly Dictionary<string, Seen> looks = new Dictionary<string, Seen>(); readonly Dictionary<string, Picture> done = new Dictionary<string, Picture>(); readonly Dictionary<int, Plan> plans = new Dictionary<int, Plan>();
  readonly Dictionary<string, DateTime> next = new Dictionary<string, DateTime>(); readonly HashSet<string> busy = new HashSet<string>(), said = new HashSet<string>(); int made; string last; bool paged; long turn;   // paged: a list turns its pages
  public Panel(Store s, string run, Func<List<ScreenPlace>> screens, Func<HashSet<string>> working, Func<bool> on) { store = s; cards = new CardStore(s); this.run = run; frames = s.At("frames"); this.screens = screens; this.working = working; this.on = on; }

  // Draws only when something changed. When no card changes by itself it ends after a short wait, and the cover starts it again when needed.
  public void Loop() {
    Directory.CreateDirectory(frames); long seen = -1; var all = new List<Card>(); DateTime changed = DateTime.UtcNow, drawn = DateTime.MinValue;
    while (on()) {
      try {
        long stamp = cards.Stamp(); bool news = stamp != seen; var now = DateTime.UtcNow;
        if (news) { cards.KeepOnly(working()); stamp = cards.Stamp(); all = cards.All(); changed = now; }
        foreach (var c in all) if (c.Live) Refresh(c);
        // Minutes for the clock and "updated", every 5 seconds for the PC's own numbers and pictures.
        if (news || drawn.Minute != now.Minute || all.Any(c => c.Alone && !c.Uses("time")) && (now - drawn).TotalSeconds >= 5 || paged && Turn(now) != turn) { turn = Turn(now); Show(all); drawn = now; }
        if (news) { seen = stamp; File.WriteAllText(Path.Combine(frames, "seen"), seen.ToString()); }
        if (all.Count == 0 || !paged && !all.Any(c => c.Live || c.Alone) && (now - changed).TotalSeconds > 20) return;
      } catch (Exception e) { Say("cards: " + e.Message); }
      if (made > 4000) { File.Delete(Path.Combine(frames, "seen")); return; }   // WPF slowly collects memory; the cover starts a fresh one
      Thread.Sleep(500); } }

  static long Turn(DateTime now) { return (long)(now.Ticks / TimeSpan.FromSeconds(Steps.PageSeconds).Ticks); }

  void Refresh(Card c) {
    DateTime t; lock (busy) { if (busy.Contains(c.Key) || next.TryGetValue(c.Key, out t) && t > DateTime.UtcNow) return; busy.Add(c.Key); }
    ThreadPool.QueueUserWorkItem(x => { try { DateTime when; var v = Source.Read(c, out when);
        cards.Locked(() => { var now = cards.Get(c.Owner, c.Id); if (now == null || now.File != c.File || now.Run != c.Run) return 0; if (now.File != null && when.Ticks == now.Updated) return 0; CardStore.Apply(now, v, when); cards.Save(now); return 0; }); }
      catch (Exception e) { Say("card " + c.Id + ": " + e.Message); }
      lock (busy) { busy.Remove(c.Key); next[c.Key] = DateTime.UtcNow.AddSeconds(c.Every); } }); }

  void Show(List<Card> all) {
    double size = cards.Settings().Size; var places = screens(); var layout = new Layout { Run = run }; paged = false;
    foreach (var c in all) try { string xaml = Draw.Full(c, frames); Seen k; if (!looks.TryGetValue(c.Key, out k) || k.Xaml != xaml) looks[c.Key] = new Seen { Xaml = xaml, Look = new Draw.Look(xaml) }; } catch (Exception e) { Say("card " + c.Id + ": " + e.Message); }   // keep the last good look
    foreach (var s in places) {
      var items = Draw.On(s, all, places).Where(c => looks.ContainsKey(c.Key)).Select(c => new Item { Card = c, Look = looks[c.Key].Look }).ToList(); Plan before; plans.TryGetValue(s.Number, out before);
      var plan = plans[s.Number] = Layouts.Solve(s, items, size, before); foreach (var x in plan.LeftOut) Say("no room for card " + x.Card.Id + " on screen " + s.Number);
      foreach (var i in plan.Shown) { string key = i.Card.Key + "\n" + s.Number, sign; int pages = i.Look.Pages(i.Shape), page = pages > 1 ? (int)(turn % pages) : 0; paged |= pages > 1; sign = looks[i.Card.Key].Xaml + "|" + i.K + "|" + i.Shape + page; Picture p;
        if (!done.TryGetValue(key, out p) || p.Sign != sign) { p = new Picture { Sign = sign, File = "card_" + Process.GetCurrentProcess().Id + "_" + ++made + ".png" }; File.WriteAllBytes(Path.Combine(frames, p.File), looks[i.Card.Key].Look.Png(i.Shape, i.K, page, out p.W, out p.H)); done[key] = p; if (made % 50 == 0) GC.Collect(); }
        layout.Items.Add(new Placed { File = p.File, X = s.X + (int)i.At.X, Y = s.Y + (int)i.At.Y, W = p.W, H = p.H }); } }
    var text = new JavaScriptSerializer().Serialize(layout);
    if (text != last) { CardStore.WriteText(Path.Combine(frames, "layout.json"), text); last = text; }
    var used = new HashSet<string>(done.Values.Select(x => x.File));
    foreach (var f in new DirectoryInfo(frames).GetFiles()) if (f.Name != "layout.json" && f.Name != "seen" && !used.Contains(f.Name) && (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds > (f.Name.StartsWith("card_") ? 15 : 3600)) try { f.Delete(); } catch (IOException) { } }
  void Say(string s) { lock (said) if (said.Count < 200 && said.Add(s)) store.Log(s); }
}
