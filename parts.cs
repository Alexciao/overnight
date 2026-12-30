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
    var mid = new Point(s / 2, s / 2); bool ring = State == "ring" || State == "now"; var color = Color ?? Paint.Of(State == "now" ? "#8FB0DC" : State == "fail" ? "#D07A72" : State == "done" ? "#7A7A7A" : "#9A9A9A");
    if (ring) { double w = s * 0.19, r = (s - w) / 2; d.DrawEllipse(null, new Pen(Paint.Of("#383838"), w), mid, r, r); double p = Math.Max(0, Math.Min(100, Percent)) / 100;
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
  const double Big = 34, Ring = 60, Dot = 20, Gap = 9, BigGap = 12, ColGap = 48; const int MostBig = 8; public const double PageSeconds = 15;
  class Line { public string Text, State; public double Percent; public bool Large; readonly Dictionary<double, FormattedText> t = new Dictionary<double, FormattedText>();
    public FormattedText At(double w) { FormattedText f; if (!t.TryGetValue(w, out f)) t[w] = f = Say(Text, Large ? Big : Font, Paint.Of(Large ? State == "fail" ? "#E08A80" : "#E0E0E0" : State == "todo" || State == "plain" ? "#ABABAB" : "#D0D0D0"), w); return f; } }
  List<Line> big, rest; int done, count;
  void Read() { if (big != null) return; var all = Fill.Items(Items).Select(x => new Line { Text = x.Text, State = x.State, Percent = x.Percent }).ToList(); count = all.Count; done = all.Count(x => x.State == "done");
    var now = all.Where(x => x.State == "now" || x.State == "doing" || x.State == "fail").ToList(); big = now.Take(MostBig).ToList(); foreach (var x in big) x.Large = true; rest = now.Skip(MostBig).Concat(all.Where(x => x.State == "todo" || x.State == "plain")).ToList(); }
  public override int Count { get { Read(); return count; } } public override int Rest { get { Read(); return rest.Count; } } public override int Going { get { Read(); return big.Count; } }
  public override int Pages(Shape s) { Read(); int page = s.Rows * Math.Max(1, s.Cols); return page == 0 ? 1 : Math.Max(1, (rest.Count + page - 1) / page); }
  protected override Size Place(Shape s, double width) {
    Read(); things.Clear(); int cols = Math.Max(1, s.Cols), pages = Pages(s); double limit = s.Width > 0 ? s.Width : 760, y = 0, w = 0;
    string head = string.Join("  \u00B7  ", new[] { string.IsNullOrEmpty(Title) ? null : Title, done == 0 ? null : done == count ? "all " + done + " done" : done + " done", pages > 1 ? (Page % pages + 1) + " of " + pages : null }.Where(x => x != null));
    if (head != "") { var t = Say(head, Small, Paint.Of("#9A9A9A"), 0); if (t.Width > 1100) t = Say(head, Small, Paint.Of("#9A9A9A"), 1100); things.Add(new Thing { T = t }); y = t.Height + 10; w = t.Width; }
    if (big.Count + rest.Count == 0) { if (count > 0) things.Add(new Thing { State = "done", X = 0, Y = y, W = Ring, H = Ring }); return new Size(Math.Max(w, Ring), y + (count > 0 ? Ring : 0)); }
    double sign = big.Any(x => x.State == "now") ? Ring : Big, x0 = 0, bottom = y, top = y;
    if (big.Count > 0) { var b = Columns(big, Math.Max(1, s.Now), limit * 1.25, sign, 18, BigGap, x0, y); bottom = y + b.Height; w = Math.Max(w, b.Width); if (s.Side) x0 = b.Width + ColGap * 1.5; else top = bottom + (rest.Count > 0 ? 18 : 0); }
    if (rest.Count > 0) { Size b;
      if (s.Rows == 0) b = Columns(rest, cols, limit, Dot, 12, Gap, x0, top);
      else { int per = s.Rows * cols, from = Page % pages * per; var cw = new double[cols]; double high = 0, at = 0;   // the room is what the largest page needs, so all pages look alike
        for (int i = 0; i < rest.Count; i++) { var t = rest[i].At(limit); cw[i % per / s.Rows] = Math.Max(cw[i % per / s.Rows], t.Width); if (i % per % s.Rows == 0) at = 0; at += Math.Max(Dot, t.Height) + Gap; high = Math.Max(high, at); }
        for (int i = from; i < Math.Min(rest.Count, from + per); i++) { int c = (i - from) / s.Rows; if ((i - from) % s.Rows == 0) at = top; Put(rest[i], limit, Dot, 12, x0 + cw.Take(c).Sum() + c * (Dot + 12 + ColGap), at); at += Math.Max(Dot, rest[i].At(limit).Height) + Gap; }
        b = new Size(cw.Sum() + cols * (Dot + 12 + ColGap) - ColGap, high - Gap); }
      w = Math.Max(w, x0 + b.Width); bottom = Math.Max(bottom, top + b.Height); }
    return new Size(Math.Ceiling(w), Math.Ceiling(bottom)); }
  void Put(Line l, double limit, double sign, double gap, double x, double y) { var t = l.At(limit); double first = t.Baseline * 1.34, size = l.State == "now" || !l.Large ? sign : Big * 0.9; bool one = t.Height < first * 1.6;
    double h = Math.Max(sign, t.Height), m = one ? (h - size) / 2 : Math.Max(0, (first - size) / 2); things.Add(new Thing { State = l.State, P = l.Percent, X = x + (sign - size) / 2, Y = y + m, W = size, H = size }); things.Add(new Thing { T = t, X = x + sign + gap, Y = y + (one ? (h - t.Height) / 2 : 0) }); }
  // In reading order, down one column and then the next. The columns are as even as possible.
  Size Columns(List<Line> l, int cols, double limit, double sign, double gap, double between, double x, double y) {
    var h = l.Select(i => Math.Max(sign, i.At(limit).Height) + between).ToList(); double most = h.Max(), sum = h.Sum(); foreach (double t in Enumerable.Range(0, l.Count).SelectMany(a => { double q = 0; return h.Skip(a).Select(v => q += v).ToList(); }).Where(v => v >= most).OrderBy(v => v)) { int n = 1; double q = 0; foreach (var v in h) { if (q + v > t + 0.01) { n++; q = 0; } q += v; } if (n <= cols) { most = t; break; } }
    double at = 0, wide = 0, left = x, high = 0; for (int i = 0; i < l.Count; i++) { if (at + h[i] > most + 0.01) { x += wide + ColGap; at = wide = 0; } Put(l[i], limit, sign, gap, x, y + at); at += h[i]; high = Math.Max(high, at); wide = Math.Max(wide, sign + gap + l[i].At(limit).Width); }
    return new Size(x + wide - left, high - between); }
}

// Amounts to compare: a name and a number above each bar, so that names are never cut.
public class Bars : Shaped {
  public string Max { get; set; } public Brush Color { get; set; } List<Fill.Amount> all; List<Fill.Amount> Read() { return all ?? (all = Fill.Amounts(Items, Max)); }
  public override int Count { get { return Read().Count; } }
  protected override Size Place(Shape s, double width) {
    things.Clear(); Read(); int cols = Math.Max(1, s.Cols), rows = (all.Count + cols - 1) / cols; const double gap = 40, bar = 12; double y = 0, w = (width - gap * (cols - 1)) / cols, bottom = 0;
    if (!string.IsNullOrEmpty(Title)) { var t = Say(Title, Small, Paint.Of("#9A9A9A"), width); things.Add(new Thing { T = t }); y = t.Height + 6; }
    var h = new double[Math.Max(1, rows)]; var texts = all.Select(a => { var n = Say(a.Number, Font, Paint.Of("#D0D0D0"), 0); return new { n, l = Say(a.Label, Font, Paint.Of("#C4C4C4"), Math.Max(40, w - n.Width - 14)) }; }).ToList(); for (int i = 0; i < all.Count; i++) h[i % rows] = Math.Max(h[i % rows], Math.Max(texts[i].l.Height, texts[i].n.Height));
    for (int i = 0; i < all.Count; i++) { int r = i % rows; double x = i / rows * (w + gap), at = y + h.Take(r).Sum() + r * (bar + 16), line = at + h[r] + 4; things.Add(new Thing { T = texts[i].l, X = x, Y = at + h[r] - texts[i].l.Height }); things.Add(new Thing { T = texts[i].n, X = x + w - texts[i].n.Width, Y = at + h[r] - texts[i].n.Height });
      things.Add(new Thing { B = Paint.Of("#2C2C2C"), X = x, Y = line, W = w, H = bar }); if (all[i].Share > 0) things.Add(new Thing { B = Color, X = x, Y = line, W = w * all[i].Share / 100, H = bar }); bottom = Math.Max(bottom, line + bar); }
    return new Size(width, Math.Max(bottom, y)); }
}
}
