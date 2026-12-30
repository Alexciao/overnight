// The pieces that card templates can use besides plain XAML: rings, lists and columns.
using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Windows; using System.Windows.Controls; using System.Windows.Documents; using System.Windows.Markup; using System.Windows.Media;

namespace Overnight.Parts {
public static class Paint {
  static readonly Dictionary<string, Brush> known = new Dictionary<string, Brush>();
  public static Brush Of(string c) { Brush b; lock (known) { if (!known.TryGetValue(c, out b)) { b = (Brush)new BrushConverter().ConvertFromInvariantString(c); b.Freeze(); known[c] = b; } } return b; }
}

// The sign before a list item. A ring that fills up when it has a percent, a check, an arrow, a circle, a cross or a dot.
public class Mark : FrameworkElement {
  public string State { get; set; } public double Percent { get; set; } public Brush Color { get; set; }
  protected override Size MeasureOverride(Size a) { return new Size(double.IsNaN(Width) ? 20 : Width, double.IsNaN(Height) ? 20 : Height); }
  static Pen P(Brush b, double w) { return new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; }
  static Geometry Path(double s, params double[] p) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(p[0] * s, p[1] * s), true, false); for (int i = 2; i < p.Length; i += 2) c.LineTo(new Point(p[i] * s, p[i + 1] * s), true, true); } return g; }
  protected override void OnRender(DrawingContext d) { Draw(d, Math.Min(RenderSize.Width, RenderSize.Height), State, Percent, Color); }
  public static void Draw(DrawingContext d, double s, string State, double Percent, Brush Color) {
    var mid = new Point(s / 2, s / 2); bool ring = State == "ring" || State == "now"; var color = Color ?? Paint.Of(State == "now" || State == "doing" ? "#8C8C8C" : State == "fail" ? "#96564F" : "#5C5C5C");
    if (ring) { double w = s * 0.19, r = (s - w) / 2; d.DrawEllipse(null, new Pen(Paint.Of("#262626"), w), mid, r, r); double p = Math.Max(0, Math.Min(100, Percent)) / 100;
      if (p >= 0.9999) d.DrawEllipse(null, new Pen(color, w), mid, r, r);
      else if (p > 0) { double a = p * 2 * Math.PI; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(mid.X, mid.Y - r), false, false); c.ArcTo(new Point(mid.X + r * Math.Sin(a), mid.Y - r * Math.Cos(a)), new Size(r, r), 0, p > 0.5, SweepDirection.Clockwise, true, false); } d.DrawGeometry(null, new Pen(color, w), g); } }
    else if (State == "doing") d.DrawGeometry(color, P(color, s * 0.06), Path(s, 0.28, 0.16, 0.82, 0.5, 0.28, 0.84));
    else if (State == "done") d.DrawGeometry(null, P(color, s * 0.12), Path(s, 0.14, 0.54, 0.4, 0.8, 0.88, 0.22));
    else if (State == "fail") { d.DrawLine(P(color, s * 0.15), new Point(s * 0.2, s * 0.2), new Point(s * 0.8, s * 0.8)); d.DrawLine(P(color, s * 0.15), new Point(s * 0.8, s * 0.2), new Point(s * 0.2, s * 0.8)); }
    else if (State == "todo") d.DrawEllipse(null, new Pen(color, s * 0.1), mid, s * 0.36, s * 0.36);
    else d.DrawEllipse(color, null, mid, s * 0.14, s * 0.14); }
}

// Lists and bars know how to draw themselves in several shapes; layout.cs picks the one that is the easiest to read.
public abstract class Shaped : FrameworkElement {
  public string Title { get; set; } public string Items { get; set; } public Shape Shape; public int Page;
  protected const double Font = 20, Small = 18; static readonly Typeface face = new Typeface("Segoe UI");
  protected static FormattedText Say(string s, double size, Brush b, double width) { var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, b); if (width > 0 && t.WidthIncludingTrailingWhitespace > width) t.MaxTextWidth = width; return t; }
  protected class Thing { public double X, Y, W, H, P; public string State; public Brush B; public FormattedText T; }
  protected List<Thing> things = new List<Thing>();
  public abstract int Count { get; } public virtual int Rest { get { return 0; } } public virtual int Going { get { return 0; } } public virtual int Pages(Shape s) { return 1; }
  protected abstract Size Place(Shape s, double width);
  protected override Size MeasureOverride(Size a) { var w = Place(Shape, a.Width); return new Size(Math.Min(a.Width, w.Width), w.Height); }
  protected override void OnRender(DrawingContext d) { foreach (var t in things) { if (t.T != null) d.DrawText(t.T, new Point(t.X, t.Y)); else if (t.State == null) d.DrawRoundedRectangle(t.B, null, new Rect(t.X, t.Y, Math.Max(t.W, t.H), t.H), t.H / 2, t.H / 2); else { d.PushTransform(new TranslateTransform(t.X, t.Y)); Mark.Draw(d, t.W, t.State, t.P, null); d.Pop(); } } }
}

// A list. What is going on now is large; what is still to do is smaller, in columns, and in pages if there is too much of it. What is done is only counted.
public class Steps : Shaped {
  const double Big = 30, Ring = 50, Dot = 20, SignGap = 18, Gap = 5.4, BigGap = 14, ColGap = 44; const int MostBig = 8; public const double PageSeconds = 15;
  class Line { public string Text, State; public double Percent; public bool Large; readonly Dictionary<double, FormattedText> t = new Dictionary<double, FormattedText>();
    public FormattedText At(double w) { FormattedText f; if (!t.TryGetValue(w, out f)) t[w] = f = Say(Text, Large ? Big : Font, Paint.Of(Large || State != "todo" && State != "plain" ? "#A0A0A0" : "#747474"), w); return f; } }
  List<Line> big, rest; int done, count;
  void Read() { if (big != null) return; var all = Fill.Items(Items).Select(x => new Line { Text = x.Text, State = x.State, Percent = x.Percent }).ToList(); count = all.Count; done = all.Count(x => x.State == "done");
    var now = all.Where(x => x.State == "now" || x.State == "doing" || x.State == "fail").ToList(); big = now.Take(MostBig).ToList(); foreach (var x in big) x.Large = true; rest = now.Skip(MostBig).Concat(all.Where(x => x.State == "todo" || x.State == "plain")).ToList(); }
  public override int Count { get { Read(); return count; } } public override int Rest { get { Read(); return rest.Count; } } public override int Going { get { Read(); return big.Count; } }
  public override int Pages(Shape s) { Read(); int page = s.Rows * Math.Max(1, s.Cols); return page == 0 ? 1 : Math.Max(1, (rest.Count + page - 1) / page); }
  protected override Size Place(Shape s, double width) {
    Read(); things.Clear(); int cols = Math.Max(1, s.Cols), pages = Pages(s); double limit = s.Width > 0 ? s.Width : 760, y = 0, w = 0;
    string head = string.Join("  \u00B7  ", new[] { string.IsNullOrEmpty(Title) ? null : Title, done == 0 ? null : done == count ? "all " + done + " done" : done + " done", pages > 1 ? (Page % pages + 1) + " of " + pages : null }.Where(x => x != null));
    if (head != "") { var t = Say(head, Small, Paint.Of("#747474"), 0); if (t.Width > 1100) t = Say(head, Small, Paint.Of("#747474"), 1100); things.Add(new Thing { T = t }); y = t.Height + 10; w = t.Width; }
    if (big.Count + rest.Count == 0) { if (count > 0) things.Add(new Thing { State = "done", X = 0, Y = y, W = Ring, H = Ring }); return new Size(Math.Max(w, Ring), y + (count > 0 ? Ring : 0)); }
    // One grid: the texts of the large and the small items start at the same places, and rows are level across the columns.
    int n = Math.Max(1, s.Now), small = rest.Count == 0 ? 1 : s.Side || big.Count == 0 ? cols : Math.Max(1, cols / n), per = s.Rows > 0 ? s.Rows * cols : rest.Count, from = Page % pages * per; double sign = big.Count > 0 && !s.Side ? Ring : Dot, bottom = y;
    double bw = big.Count == 0 ? 0 : Ring + SignGap + big.Max(l => l.At(limit * 1.25).Width), rw = rest.Count == 0 ? 0 : sign + SignGap + rest.Max(l => l.At(limit).Width);
    if (big.Count > 0 && !s.Side && rest.Count > 0) { double pitch = Math.Max(bw + ColGap, small * (rw + ColGap)); bw = pitch - ColGap; rw = pitch / small - ColGap; }
    if (big.Count > 0) { bottom = y + Grid(big, 0, big.Count, (big.Count + n - 1) / n, limit * 1.25, Ring, bw, BigGap, 0, y, true); w = Math.Max(w, Math.Min(n, big.Count) * (bw + ColGap) - ColGap); }
    if (rest.Count > 0) { double x0 = big.Count > 0 && s.Side ? w + ColGap * 1.5 : 0, top = big.Count > 0 && !s.Side ? bottom + 24 : big.Count > 0 ? y + (Ring - 26.6) / 2 : y, high = 0; int rows = s.Rows > 0 ? s.Rows : (rest.Count + cols - 1) / cols;
      for (int i = 0; i < rest.Count; i += per) high = Math.Max(high, Grid(rest, i, Math.Min(per, rest.Count - i), rows, limit, sign, rw, Gap, x0, top, i == from));   // every page gets the room of the largest one
      w = Math.Max(w, x0 + cols * (rw + ColGap) - ColGap); bottom = Math.Max(bottom, top + high); }
    return new Size(Math.Ceiling(w), Math.Ceiling(bottom)); }
  // Down one column and then the next. Gives the height.
  double Grid(List<Line> l, int from, int count, int rows, double limit, double sign, double width, double gap, double x, double y, bool draw) {
    var h = new double[Math.Min(rows, count)]; for (int i = 0; i < count; i++) h[i % rows] = Math.Max(h[i % rows], Math.Max(l[from + i].Large ? Ring : Dot, l[from + i].At(limit).Height));
    if (draw) for (int i = 0; i < count; i++) Put(l[from + i], limit, sign, x + i / rows * (width + ColGap), y + h.Take(i % rows).Sum() + i % rows * gap); return h.Sum() + (h.Length - 1) * gap; }
  void Put(Line l, double limit, double sign, double x, double y) { var t = l.At(limit); double size = !l.Large ? Dot : l.State == "now" ? Ring : Ring * 0.7, h = Math.Max(l.Large ? Ring : Dot, t.Height);
    things.Add(new Thing { State = l.State, P = l.Percent, X = x + (sign - size) / 2, Y = y + (h - size) / 2, W = size, H = size }); things.Add(new Thing { T = t, X = x + sign + SignGap, Y = y + (h - t.Height) / 2 }); }
}

// Amounts to compare: a name and a number above each bar, so that names are never cut.
public class Bars : Shaped {
  public string Max { get; set; } public Brush Color { get; set; } List<Fill.Amount> all; List<Fill.Amount> Read() { return all ?? (all = Fill.Amounts(Items, Max)); }
  public override int Count { get { return Read().Count; } }
  protected override Size Place(Shape s, double width) {
    things.Clear(); Read(); int cols = Math.Max(1, s.Cols), rows = (all.Count + cols - 1) / cols; const double gap = 40, bar = 12; double y = 0, w = (width - gap * (cols - 1)) / cols, bottom = 0;
    if (!string.IsNullOrEmpty(Title)) { var t = Say(Title, Small, Paint.Of("#747474"), width); things.Add(new Thing { T = t }); y = t.Height + 6; }
    var h = new double[Math.Max(1, rows)]; var texts = all.Select(a => { var n = Say(a.Number, Font, Paint.Of("#A0A0A0"), 0); return new { n, l = Say(a.Label, Font, Paint.Of("#A0A0A0"), Math.Max(40, w - n.Width - 14)) }; }).ToList(); for (int i = 0; i < all.Count; i++) h[i % rows] = Math.Max(h[i % rows], Math.Max(texts[i].l.Height, texts[i].n.Height));
    for (int i = 0; i < all.Count; i++) { int r = i % rows; double x = i / rows * (w + gap), at = y + h.Take(r).Sum() + r * (bar + 16), line = at + h[r] + 4; things.Add(new Thing { T = texts[i].l, X = x, Y = at + h[r] - texts[i].l.Height }); things.Add(new Thing { T = texts[i].n, X = x + w - texts[i].n.Width, Y = at + h[r] - texts[i].n.Height });
      things.Add(new Thing { B = Paint.Of("#232323"), X = x, Y = line, W = w, H = bar }); if (all[i].Share > 0) things.Add(new Thing { B = Color, X = x, Y = line, W = w * all[i].Share / 100, H = bar }); bottom = Math.Max(bottom, line + bar); }
    return new Size(width, Math.Max(bottom, y)); }
}
}
