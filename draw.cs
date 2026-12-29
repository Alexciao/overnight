// Turns cards into pictures and decides where they go. Runs in its own process (_panel), so a bad card can never break the cover.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Text; using System.Text.RegularExpressions; using System.Threading; using System.Web.Script.Serialization;
using System.Windows; using System.Windows.Markup; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading;

public class ScreenPlace { public int Number, X, Y, W, H; public string Id; }
public class Placed { public string File; public int X, Y, W, H; }
public class Layout { public string Run; public List<Placed> Items = new List<Placed>(); }

public static class Draw {
  public static readonly string[] Places = { "bottom", "top", "center", "left", "right", "top-left", "top-right", "bottom-left", "bottom-right" };
  // What every card gets around it. Colours are soft on purpose: someone may sleep next to this.
  const string Head = @"<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='Black' Padding='4' TextOptions.TextFormattingMode='Ideal' Typography.NumeralAlignment='Tabular' TextBlock.TextAlignment='{0}'>
<Border.Resources>
  <SolidColorBrush x:Key='Text' Color='#C4C4C4'/><SolidColorBrush x:Key='Quiet' Color='#9A9A9A'/><SolidColorBrush x:Key='Track' Color='#2C2C2C'/><SolidColorBrush x:Key='Tone' Color='{1}'/>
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
    return string.Format(Head, c.At.EndsWith("left") ? "Left" : c.At.EndsWith("right") ? "Right" : "Center", Fill.Tone(c)) + body + foot + "</StackPanel></Border>"; }

  public static byte[] Png(string xaml, Card c, double scale, double maxW, double maxH, out int w, out int h) {
    RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
    FrameworkElement e; try { e = (FrameworkElement)XamlReader.Parse(xaml); } catch (XamlParseException x) { throw new Exception("the card's XAML is wrong: " + (x.InnerException ?? x).Message); } catch (System.Xml.XmlException x) { throw new Exception("the card's XAML is wrong: " + x.Message); }
    HideEmpty(e);
    if (c.Width > 0) e.Width = Math.Min(c.Width, maxW); else e.MaxWidth = Math.Min(760, maxW); e.MaxHeight = maxH;
    e.Measure(new Size(maxW, maxH)); e.Arrange(new Rect(e.DesiredSize)); e.UpdateLayout();
    w = Math.Max(1, (int)Math.Ceiling(e.ActualWidth * scale)); h = Math.Max(1, (int)Math.Ceiling(e.ActualHeight * scale));
    var b = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(e);
    var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); var o = new MemoryStream(); p.Save(o);
    Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.Background); return o.ToArray(); }

  // An unused field should not leave a gap.
  static void HideEmpty(DependencyObject o) { var t = o as System.Windows.Controls.TextBlock; if (t != null && new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text.Trim() == "") t.Visibility = Visibility.Collapsed; foreach (var x in LogicalTreeHelper.GetChildren(o)) if (x is DependencyObject) HideEmpty((DependencyObject)x); }

  public class Picture { public Card Card; public ScreenPlace Screen; public int W, H; public string File; public byte[] Data; }
  public static double Scale = 2;   // from the settings
  public static double ScaleOn(ScreenPlace s, Card c) { return s.H / 1080.0 * c.Scale * Scale; }
  public static IEnumerable<ScreenPlace> ScreensOf(Card c, List<ScreenPlace> all) { if (c.Screen == "all") return all; int n; if (!int.TryParse(c.Screen, out n)) n = 1; return all.Where(s => s.Number == n); }

  // Cards in the same place are stacked. Whatever does not fit any more is left out.
  public static List<KeyValuePair<Picture, Placed>> Place(List<Picture> pics) {
    var r = new List<KeyValuePair<Picture, Placed>>();
    foreach (var g in pics.GroupBy(p => p.Screen.Number + " " + p.Card.At)) {
      var s = g.First().Screen; string at = g.First().Card.At; int margin = (int)(s.H * 0.05), gap = (int)(s.H * 0.02);
      if (at.Contains("%")) { var xy = at.Split(',').Select(x => double.Parse(x.Trim().TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture) / 100).ToArray(); int down = 0;
        foreach (var p in g) { r.Add(Pair(p, s.X + Clamp((int)(s.W * xy[0]) - p.W / 2, s.W - p.W), s.Y + Clamp((int)(s.H * xy[1]) - p.H / 2 + down, s.H - p.H))); down += p.H + gap; } continue; }
      var fit = new List<Picture>(); int total = -gap; foreach (var p in g) if (total + gap + p.H <= s.H - 2 * margin) { fit.Add(p); total += gap + p.H; }
      int y = at.StartsWith("top") ? margin : at.StartsWith("bottom") ? s.H - margin - total : (s.H - total) / 2;
      foreach (var p in fit) { int x = at.EndsWith("left") ? margin : at.EndsWith("right") ? s.W - margin - p.W : (s.W - p.W) / 2; r.Add(Pair(p, s.X + x, s.Y + y)); y += p.H + gap; } }
    return r; }
  static int Clamp(int v, int max) { return Math.Max(0, Math.Min(v, Math.Max(0, max))); }
  static KeyValuePair<Picture, Placed> Pair(Picture p, int x, int y) { return new KeyValuePair<Picture, Placed>(p, new Placed { File = p.File, X = x, Y = y, W = p.W, H = p.H }); }
  public static Picture Make(Card c, ScreenPlace s, string xaml) { double k = ScaleOn(s, c); int w, h; var d = Png(xaml, c, k, s.W * 0.9 / k, s.H * 0.9 / k, out w, out h); return new Picture { Card = c, Screen = s, W = w, H = h, Data = d }; }
}

// The process behind the cards while the mode is on.
public class Panel {
  readonly Store store; readonly CardStore cards; readonly string run, frames; readonly Func<List<ScreenPlace>> screens; readonly Func<HashSet<string>> working; readonly Func<bool> on;
  readonly Dictionary<string, KeyValuePair<string, Draw.Picture>> done = new Dictionary<string, KeyValuePair<string, Draw.Picture>>();
  readonly Dictionary<string, DateTime> next = new Dictionary<string, DateTime>(); readonly HashSet<string> busy = new HashSet<string>(), said = new HashSet<string>(); int made; string last;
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
        if (news || drawn.Minute != now.Minute || all.Any(c => c.Alone && !c.Uses("time")) && (now - drawn).TotalSeconds >= 5) { Show(all); drawn = now; }
        if (news) { seen = stamp; File.WriteAllText(Path.Combine(frames, "seen"), seen.ToString()); }
        if (all.Count == 0 || !all.Any(c => c.Live || c.Alone) && (now - changed).TotalSeconds > 20) return;
      } catch (Exception e) { Say("cards: " + e.Message); }
      if (made > 4000) { File.Delete(Path.Combine(frames, "seen")); return; }   // WPF slowly collects memory; the cover starts a fresh one
      Thread.Sleep(500); } }

  void Refresh(Card c) {
    DateTime t; lock (busy) { if (busy.Contains(c.Key) || next.TryGetValue(c.Key, out t) && t > DateTime.UtcNow) return; busy.Add(c.Key); }
    ThreadPool.QueueUserWorkItem(x => { try { DateTime when; var v = Source.Read(c, out when);
        cards.Locked(() => { var now = cards.Get(c.Owner, c.Id); if (now == null || now.File != c.File || now.Run != c.Run) return 0; if (now.File != null && when.Ticks == now.Updated) return 0; CardStore.Apply(now, v, when); cards.Save(now); return 0; }); }
      catch (Exception e) { Say("card " + c.Id + ": " + e.Message); }
      lock (busy) { busy.Remove(c.Key); next[c.Key] = DateTime.UtcNow.AddSeconds(c.Every); } }); }

  void Show(List<Card> all) {
    Draw.Scale = cards.Settings().Scale; all = CardStore.WithoutDoubles(all); var places = screens(); var pics = new List<Draw.Picture>();
    foreach (var c in all) foreach (var s in Draw.ScreensOf(c, places)) {
      string key = c.Key + "\n" + s.Number; KeyValuePair<string, Draw.Picture> old; bool had = done.TryGetValue(key, out old);
      try { string xaml = Draw.Full(c, frames), sign = xaml + "|" + s.W + "x" + s.H + "|" + c.Width + "|" + c.Scale * Draw.Scale;
        if (!had || old.Key != sign) { var p = Draw.Make(c, s, xaml); p.File = "card_" + Process.GetCurrentProcess().Id + "_" + ++made + ".png"; File.WriteAllBytes(Path.Combine(frames, p.File), p.Data); p.Data = null; old = done[key] = new KeyValuePair<string, Draw.Picture>(sign, p); had = true; if (made % 50 == 0) GC.Collect(); }
      } catch (Exception e) { Say("card " + c.Id + ": " + e.Message); }   // keep the last good picture
      if (had) { old.Value.Card = c; old.Value.Screen = s; pics.Add(old.Value); } }
    var text = new JavaScriptSerializer().Serialize(new Layout { Run = run, Items = Draw.Place(pics).Select(x => x.Value).ToList() });
    if (text != last) { CardStore.WriteText(Path.Combine(frames, "layout.json"), text); last = text; }
    var used = new HashSet<string>(done.Values.Select(x => x.Value.File));
    foreach (var f in new DirectoryInfo(frames).GetFiles()) if (f.Name != "layout.json" && f.Name != "seen" && !used.Contains(f.Name) && (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds > (f.Name.StartsWith("card_") ? 15 : 3600)) try { f.Delete(); } catch (IOException) { } }
  void Say(string s) { lock (said) if (said.Count < 200 && said.Add(s)) store.Log(s); }
}
