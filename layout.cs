// Decides where cards go and how large they are: as large as possible, never on top of each other.
// Only arithmetic here, no drawing. Sizes are in pixels from the top left corner of one screen.
using System; using System.Collections.Generic; using System.Linq;

public struct Box { public double X, Y, W, H; public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; } }

// One card on one screen. Natural: its size at scale 1, for every width in Layouts.Wraps. K: its scale.
public class Item { public Card Card; public Box[] Natural; public double K; public Box At; public int Wrap; public bool Top { get { return Card.Uses("time"); } } }

public class Plan { public string Sign, Kind; public int Wrap; public double K; public int[] Cuts; public Dictionary<string, double> Ks = new Dictionary<string, double>(); public List<Item> Shown = new List<Item>(), LeftOut = new List<Item>(); }

public static class Layouts {
  public static readonly double[] Wraps = { 760, 540 };       // long text may break into shorter lines if that makes everything larger
  const double Normal = 2;                                     // the scale of "size 1": large enough to read from a bed
  const double Step = 1.08, Smallest = 0.5, KeepSimple = 0.75, GrowAlone = 1.4;

  // size: how large cards may get, 2 = twice the normal size. before: the last plan, kept while it is still good, so cards do not jump around.
  public static Plan Solve(ScreenPlace s, List<Item> all, double size, Plan before) {
    double unit = Math.Min(s.W, s.H) / 1080.0, gap = 30 * unit, cap = Normal * size * unit; var free = new Box(54 * unit, 54 * unit, s.W - 108 * unit, s.H - 108 * unit);
    string sign = s.W + "x" + s.H + " " + size + " " + string.Join("|", all.Select(i => i.Card.Key));
    var l = all.OrderBy(i => i.Top ? 0 : 1).ToList(); var leftOut = new List<Item>(); Plan best = null;
    while (l.Count > 0) {
      for (int w = 0; w < Wraps.Length; w++) { var p = Best(l, w, cap, Smallest * unit, free, gap); if (p != null && (best == null || p.K > best.K * 1.15)) best = p; }
      if (best != null) break;
      leftOut.Insert(0, l[l.Count - 1]); l.RemoveAt(l.Count - 1); }   // no room even when tiny: the last one goes
    if (best == null) best = new Plan { Kind = "none" };
    else if (before != null && before.Sign == sign && before.LeftOut.Count == 0 && leftOut.Count == 0 && before.K * 1.2 >= best.K && Try(before, l, i => before.Ks[i.Card.Key], free, gap)) best = before;
    else Grow(best, l, cap, free, gap);
    best.Sign = sign; best.Shown = l; best.LeftOut = leftOut; return best; }

  // The largest common scale. The simple picture, the clock at the top and the rest at the bottom, stays unless rows or columns are clearly larger.
  static Plan Best(List<Item> l, int wrap, double cap, double min, Box free, double gap) {
    Plan simple = null, flow = null;
    for (double k = cap; k >= min && (simple == null || flow == null); k /= Step) {
      if (simple == null) { var p = new Plan { Kind = "simple", Wrap = wrap, K = k }; if (Try(p, l, i => k, free, gap)) simple = p; }
      if (flow == null) foreach (var kind in new[] { "rows", "columns" }) { var p = Flow(l, kind, wrap, k, free, gap); if (p != null && Try(p, l, i => k, free, gap)) { flow = p; break; } } }
    return simple != null && (flow == null || simple.K >= flow.K * KeepSimple) ? simple : flow; }

  // Cards that are not in the way of anything may grow a bit more than the rest.
  static void Grow(Plan p, List<Item> l, double cap, Box free, double gap) {
    foreach (var i in l) p.Ks[i.Card.Key] = p.K; var todo = l.ToList();
    while (todo.Count > 0) foreach (var i in todo.ToList()) { double old = p.Ks[i.Card.Key], next = old * Step;
        if (next <= Math.Min(cap, p.K * GrowAlone) * 1.001) { p.Ks[i.Card.Key] = next; if (Try(p, l, x => p.Ks[x.Card.Key], free, gap)) continue; p.Ks[i.Card.Key] = old; }
        todo.Remove(i); }
    Try(p, l, x => p.Ks[x.Card.Key], free, gap); }

  // Rows of cards (or columns): the split that needs the least room at this scale.
  static Plan Flow(List<Item> l, string kind, int wrap, double k, Box r, double gap) {
    bool rows = kind == "rows"; int n = l.Count; double along = rows ? r.W : r.H, across = rows ? r.H : r.W; var best = new double[n + 1]; var from = new int[n + 1];
    for (int j = 1; j <= n; j++) { best[j] = double.MaxValue; double sum = -gap, thick = 0;
      for (int i = j - 1; i >= 0; i--) { var a = l[i].Natural[wrap]; sum += gap + k * (rows ? a.W : a.H); thick = Math.Max(thick, k * (rows ? a.H : a.W)); if (sum > along) break;
        double t = best[i] == double.MaxValue ? best[i] : best[i] + (i > 0 ? gap : 0) + thick; if (t < best[j]) { best[j] = t; from[j] = i; } } }
    if (best[n] > across) return null; var cuts = new List<int>(); for (int j = n; j > 0; j = from[j]) cuts.Insert(0, from[j]);
    return new Plan { Kind = kind, Wrap = wrap, K = k, Cuts = cuts.ToArray() }; }

  // Puts the cards where the plan says, with these scales. False if that does not fit.
  static bool Try(Plan p, List<Item> l, Func<Item, double> scale, Box r, double gap) {
    foreach (var i in l) { i.K = scale(i); i.Wrap = p.Wrap; i.At = new Box(0, 0, i.K * i.Natural[p.Wrap].W, i.K * i.Natural[p.Wrap].H); if (i.At.W > r.W || i.At.H > r.H) return false; }
    if (p.Kind == "simple") { double room = r.H - l.Sum(i => i.At.H) - gap * (l.Count - 1), y = r.Y; if (room < 0) return false;
      for (int n = 0; n < l.Count; n++) { var i = l[n]; if (!i.Top && (n == 0 || l[n - 1].Top)) y += room; i.At.X = r.X + (r.W - i.At.W) / 2; i.At.Y = y; y += i.At.H + gap; }
      return true; }
    bool rows = p.Kind == "rows"; double along = rows ? r.W : r.H, across = rows ? r.H : r.W;
    var groups = p.Cuts.Select((c, i) => l.Skip(c).Take((i + 1 < p.Cuts.Length ? p.Cuts[i + 1] : l.Count) - c).ToList()).ToList();
    var thick = groups.Select(g => g.Max(i => rows ? i.At.H : i.At.W)).ToList(); double left = across - thick.Sum() - gap * (groups.Count - 1); if (left < -0.5) return false;
    // Rows reach from the top to the bottom, one row alone is in the middle. Columns are spread evenly.
    bool ends = rows && groups.Count > 1; double each = left / (ends ? groups.Count - 1 : groups.Count + 1), at = ends ? 0 : each;
    for (int g = 0; g < groups.Count; g++) { double room = along - groups[g].Sum(i => rows ? i.At.W : i.At.H) - gap * (groups[g].Count - 1); if (room < -0.5) return false; double space = room / (groups[g].Count + 1), pos = space;
      foreach (var i in groups[g]) { double off = at + (thick[g] - (rows ? i.At.H : i.At.W)) / 2; i.At.X = r.X + (rows ? pos : off); i.At.Y = r.Y + (rows ? off : pos); pos += (rows ? i.At.W : i.At.H) + gap + space; }
      at += thick[g] + gap + each; }
    return true; }
}
