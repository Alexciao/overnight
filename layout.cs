// Decides where cards go and how large they are: as large as possible, never on top of each other.
// Only arithmetic here, no drawing. Sizes are in pixels from the top left corner of one screen.
using System; using System.Collections.Generic; using System.Globalization; using System.Linq;

public struct Box { public double X, Y, W, H;
  public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
  public bool Hits(Box o, double gap) { return X < o.X + o.W + gap - 0.5 && o.X < X + W + gap - 0.5 && Y < o.Y + o.H + gap - 0.5 && o.Y < Y + H + gap - 0.5; }
  public bool Inside(Box o) { return X >= o.X - 0.5 && Y >= o.Y - 0.5 && X + W <= o.X + o.W + 0.5 && Y + H <= o.Y + o.H + 0.5; } }

// One card on one screen. Natural: its size at scale 1, for every width in Layouts.Wraps.
public class Item { public Card Card; public Box[] Natural; public double K; public Box At; public string Align = "Center"; public int Wrap;
  // The place somebody asked for; without one the clock goes to the top and the rest to the bottom.
  public string Place { get { return Card.At == "auto" ? (Card.Uses("time") ? "top" : "bottom") : Card.At; } }
  public string Sign { get { return Card.Key + "|" + Card.At + "|" + Card.Pin + "|" + Card.Scale + "|" + Card.Width + "|" + Card.Order; } } }

public class Plan { public string Sign, Kind; public int Wrap; public double K; public Box Region; public int[] Cuts; public Dictionary<string, double> Ks = new Dictionary<string, double>();
  public List<Item> Shown = new List<Item>(), LeftOut = new List<Item>(); }

public static class Layouts {
  public static readonly string[] Places = { "top", "bottom", "center", "left", "right", "top-left", "top-right", "bottom-left", "bottom-right" };
  public static readonly double[] Wraps = { 760, 540 };       // long text may break into shorter lines if that makes everything larger
  public const double Normal = 2;                              // the scale of "size 1": large enough to read from a bed
  const double Step = 1.08, Smallest = 0.5, KeepPlaces = 0.75, GrowAlone = 1.4;

  // size: how large cards may get, 2 = twice the normal size. before: the last plan, kept while it is still good, so cards do not jump around.
  public static Plan Solve(ScreenPlace s, List<Item> all, double size, Plan before) {
    double unit = Math.Min(s.W, s.H) / 1080.0, gap = 30 * unit, cap = Normal * size * unit; var free = new Box(54 * unit, 54 * unit, s.W - 108 * unit, s.H - 108 * unit); var screen = new Box(0, 0, s.W, s.H);
    string sign = s.W + "x" + s.H + " " + size + " " + string.Join(" ", all.Select(i => i.Sign));
    // Pinned cards first: exactly where and as large as asked, the others go around them.
    var pinned = all.Where(i => i.Card.Pin).ToList(); foreach (var p in pinned) { p.Wrap = 0; p.K = Math.Min(Normal * p.Card.Scale * unit, Math.Min(free.W / p.Natural[0].W, free.H / p.Natural[0].H)); }
    AtPlaces(pinned, free, screen, gap); var pins = pinned.Select(p => p.At).ToList();
    var autos = all.Where(i => !i.Card.Pin).ToList(); var leftOut = new List<Item>(); Plan best = null; var regions = Regions(free, pins, gap);
    while (autos.Count > 0) {
      for (int w = 0; w < Wraps.Length; w++) { var p = Best(autos, w, cap, Smallest * unit, free, screen, regions, pins, gap); if (p != null && (best == null || p.K > best.K * 1.15)) best = p; }
      if (best != null) break;
      leftOut.Insert(0, autos[autos.Count - 1]); autos.RemoveAt(autos.Count - 1); }   // no room even when tiny: the last one goes
    if (best == null) best = new Plan { Kind = "none" };
    else if (before != null && before.Sign == sign && before.LeftOut.Count == 0 && leftOut.Count == 0 && before.K * 1.2 >= best.K && Try(before, autos, i => before.Ks[i.Card.Key], free, screen, pins, gap)) best = before;
    else Grow(best, autos, cap, free, screen, pins, gap);
    best.Sign = sign; best.Shown = pinned.Concat(autos).ToList(); best.LeftOut = leftOut; return best; }

  // The largest common scale. Everybody keeps the place they asked for, unless moving makes the cards clearly larger.
  static Plan Best(List<Item> l, int wrap, double cap, double min, Box free, Box screen, List<Box> regions, List<Box> pins, double gap) {
    Plan stay = null, move = null;
    for (double k = cap; k >= min && (stay == null || move == null); k /= Step) {
      if (stay == null) { var p = new Plan { Kind = "places", Wrap = wrap, K = k }; if (Try(p, l, i => k * i.Card.Scale, free, screen, pins, gap)) stay = p; }
      if (move == null) foreach (var r in regions) { foreach (var kind in new[] { "rows", "columns" }) { var p = Flow(l, kind, wrap, k, r, gap); if (p != null && Try(p, l, i => k * i.Card.Scale, free, screen, pins, gap)) { move = p; break; } } if (move != null) break; } }
    return stay != null && (move == null || stay.K >= move.K * KeepPlaces) ? stay : move; }

  // Cards that are not in the way of anything may grow a bit more than the rest.
  static void Grow(Plan p, List<Item> l, double cap, Box free, Box screen, List<Box> pins, double gap) {
    foreach (var i in l) p.Ks[i.Card.Key] = p.K * i.Card.Scale; var todo = l.ToList();
    while (todo.Count > 0) foreach (var i in todo.ToList()) { double old = p.Ks[i.Card.Key], next = old * Step;
        if (next <= Math.Min(cap, p.K * GrowAlone) * i.Card.Scale * 1.001) { p.Ks[i.Card.Key] = next; if (Try(p, l, x => p.Ks[x.Card.Key], free, screen, pins, gap)) continue; p.Ks[i.Card.Key] = old; }
        todo.Remove(i); }
    Try(p, l, x => p.Ks[x.Card.Key], free, screen, pins, gap); }

  static int Row(Item i) { var a = i.Place; if (a.Contains("%")) { double y = Point(a)[1]; return y < 0.34 ? 0 : y > 0.66 ? 2 : 1; } return a.StartsWith("top") ? 0 : a.StartsWith("bottom") ? 2 : 1; }
  static int Side(Item i) { var a = i.Place; if (a.Contains("%")) { double x = Point(a)[0]; return x < 0.34 ? 0 : x > 0.66 ? 2 : 1; } return a.EndsWith("left") ? 0 : a.EndsWith("right") ? 2 : 1; }
  static double[] Point(string at) { return at.Split(',').Select(x => double.Parse(x.Trim().TrimEnd('%'), CultureInfo.InvariantCulture) / 100).ToArray(); }
  // Reading order follows the wishes: who asked for the top comes first.
  static List<Item> Sorted(List<Item> l, bool rows) { return (rows ? l.OrderBy(Row).ThenBy(Side) : l.OrderBy(Side).ThenBy(Row)).ToList(); }

  // Rows of cards (or columns): the split that needs the least room at this scale.
  static Plan Flow(List<Item> l, string kind, int wrap, double k, Box r, double gap) {
    bool rows = kind == "rows"; var o = Sorted(l, rows); int n = o.Count; double along = rows ? r.W : r.H, across = rows ? r.H : r.W; var best = new double[n + 1]; var from = new int[n + 1];
    for (int j = 1; j <= n; j++) { best[j] = double.MaxValue; double sum = -gap, thick = 0;
      for (int i = j - 1; i >= 0; i--) { double q = k * o[i].Card.Scale; var a = o[i].Natural[wrap]; sum += gap + q * (rows ? a.W : a.H); thick = Math.Max(thick, q * (rows ? a.H : a.W)); if (sum > along) break;
        double t = best[i] == double.MaxValue ? best[i] : best[i] + (i > 0 ? gap : 0) + thick; if (t < best[j]) { best[j] = t; from[j] = i; } } }
    if (best[n] > across) return null; var cuts = new List<int>(); for (int j = n; j > 0; j = from[j]) cuts.Insert(0, from[j]);
    return new Plan { Kind = kind, Wrap = wrap, K = k, Region = r, Cuts = cuts.ToArray() }; }

  // Puts the cards where the plan says, with these scales. False if that does not fit.
  static bool Try(Plan p, List<Item> l, Func<Item, double> scale, Box free, Box screen, List<Box> pins, double gap) {
    foreach (var i in l) { i.K = scale(i); i.Wrap = p.Wrap; i.At = new Box(0, 0, i.K * i.Natural[p.Wrap].W, i.K * i.Natural[p.Wrap].H); if (i.At.W > free.W || i.At.H > free.H) return false; }
    if (p.Kind == "places") { AtPlaces(l, free, screen, gap);
      for (int a = 0; a < l.Count; a++) { if (!l[a].At.Inside(l[a].Place.Contains("%") ? screen : free) || pins.Any(x => x.Hits(l[a].At, gap))) return false; for (int b = 0; b < a; b++) if (l[a].At.Hits(l[b].At, gap)) return false; }
      return true; }
    bool rows = p.Kind == "rows"; var o = Sorted(l, rows); var r = p.Region; double along = rows ? r.W : r.H, across = rows ? r.H : r.W;
    var groups = p.Cuts.Select((c, i) => o.Skip(c).Take((i + 1 < p.Cuts.Length ? p.Cuts[i + 1] : o.Count) - c).ToList()).ToList();
    var thick = groups.Select(g => g.Max(i => rows ? i.At.H : i.At.W)).ToList(); double left = across - thick.Sum() - gap * (groups.Count - 1); if (left < -0.5) return false;
    // Rows reach from the top to the bottom; one row alone goes where its cards wanted to be. Columns are spread evenly.
    double each = rows ? (groups.Count > 1 ? left / (groups.Count - 1) : 0) : left / (groups.Count + 1), at = rows ? (groups.Count > 1 ? 0 : left * o.Average(i => Row(i)) / 2) : each;
    for (int g = 0; g < groups.Count; g++) { double room = along - groups[g].Sum(i => rows ? i.At.W : i.At.H) - gap * (groups[g].Count - 1); if (room < -0.5) return false; double space = room / (groups[g].Count + 1), pos = space;
      foreach (var i in groups[g]) { double off = at + (thick[g] - (rows ? i.At.H : i.At.W)) / 2; i.At.X = r.X + (rows ? pos : off); i.At.Y = r.Y + (rows ? off : pos); i.Align = "Center"; pos += (rows ? i.At.W : i.At.H) + gap + space; }
      at += thick[g] + gap + each; }
    return true; }

  // Every card in the place it asked for. Cards in the same place are stacked.
  static void AtPlaces(List<Item> l, Box free, Box screen, double gap) {
    foreach (var i in l) i.At = new Box(0, 0, i.K * i.Natural[i.Wrap].W, i.K * i.Natural[i.Wrap].H);
    foreach (var g in l.GroupBy(i => i.Place)) { double total = g.Sum(i => i.At.H) + gap * (g.Count() - 1), y; string at = g.Key; double[] xy = at.Contains("%") ? Point(at) : null;
      y = xy != null ? Math.Max(0, Math.Min(screen.H * xy[1] - total / 2, screen.H - total)) : at.StartsWith("top") ? free.Y : at.StartsWith("bottom") ? free.Y + free.H - total : free.Y + (free.H - total) / 2;
      foreach (var i in g) { i.At.X = xy != null ? Math.Max(0, Math.Min(screen.W * xy[0] - i.At.W / 2, screen.W - i.At.W)) : at.EndsWith("left") ? free.X : at.EndsWith("right") ? free.X + free.W - i.At.W : free.X + (free.W - i.At.W) / 2; i.At.Y = y; y += i.At.H + gap;
        i.Align = at.EndsWith("left") ? "Left" : at.EndsWith("right") ? "Right" : "Center"; } } }

  // The empty rectangles around pinned cards, largest first.
  static List<Box> Regions(Box free, List<Box> pins, double gap) {
    if (pins.Count == 0) return new List<Box> { free }; if (pins.Count > 6) pins = pins.Take(6).ToList();
    var xs = new[] { free.X, free.X + free.W }.Concat(pins.SelectMany(p => new[] { p.X - gap, p.X + p.W + gap })).Where(x => x >= free.X && x <= free.X + free.W).Distinct().OrderBy(x => x).ToList();
    var ys = new[] { free.Y, free.Y + free.H }.Concat(pins.SelectMany(p => new[] { p.Y - gap, p.Y + p.H + gap })).Where(y => y >= free.Y && y <= free.Y + free.H).Distinct().OrderBy(y => y).ToList(); var r = new List<Box>();
    foreach (var a in xs) foreach (var b in xs) foreach (var c in ys) foreach (var d in ys) if (b > a && d > c) { var x = new Box(a, c, b - a, d - c); if (!pins.Any(p => p.Hits(x, gap))) r.Add(x); }
    return r.Where(a => !r.Any(b => (b.W != a.W || b.H != a.H) && a.Inside(b))).OrderByDescending(a => a.W * a.H).ToList(); }
}
