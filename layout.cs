// Decides where cards go and how large they are, from what each card is and how much is in it.
// Only arithmetic here, no drawing. Sizes are in pixels from the top left corner of one screen.
using System; using System.Collections.Generic; using System.Linq;

public struct Box { public double X, Y, W, H; public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; } }

// One way to draw a card. Width: how wide text may get at scale 1 (Exact: the card is exactly this wide). The rest is for lists and bars.
// Cols: columns. Side: what is going on now stands left of the rest, not above it. Now: how many columns that part has. Rows: lines on a page, 0 = no pages.
public struct Shape : IEquatable<Shape> { public int Cols, Now, Rows; public double Width; public bool Exact, Side;
  public bool Equals(Shape s) { return Cols == s.Cols && Now == s.Now && Rows == s.Rows && Width == s.Width && Exact == s.Exact && Side == s.Side; } public override bool Equals(object o) { return o is Shape && Equals((Shape)o); }
  public override int GetHashCode() { return Cols + Now * 8 + Rows * 32 + (Side ? 8192 : 0) + (Exact ? 16384 : 0) + (int)Width * 32768; }
  public override string ToString() { return Cols + " " + Now + " " + Rows + " " + Width + " " + Exact + Side; } }

// Main: has much to read and gets the most room. Dock: a bar, which can stretch. Small: compact, a few words or a number. Clock: goes where there is space.
public enum Role { Clock, Small, Dock, Main }

// How large a card is in a shape, at scale 1. draw.cs measures it.
public interface IMeasured { Box Size(Shape s); int Pages(Shape s); int Rest { get; } int Going { get; } int Count { get; } }

// One card on one screen. K: its scale. Slot: the room it has, so it can change a little without moving anything.
public class Item {
  public Card Card; public IMeasured Look; public double K; public Box At, Slot, First; public Shape Shape; public int Count;
  Role? role; public Role Role { get { return (role ?? (role = Find())).Value; } }
  Role Find() { return Card.Uses("time") ? Role.Clock : !Card.Fixed && (Card.Uses("percent") || Card.Template.Contains("<o:Bars")) ? Role.Dock : Card.Uses("cpu") || Card.Uses("limits") || Card.Uses("unit") && !Card.Uses("points") || Card.Uses("text") && Card.Uses("note") ? Role.Small : Role.Main; }
  bool? list; public bool List { get { return (list ?? (list = Role == Role.Main && Card.Template.Contains("<o:Steps"))).Value; } }
  public bool Caption { get { return Role == Role.Small && Card.Uses("text"); } }
  readonly Dictionary<Shape, Box> known = new Dictionary<Shape, Box>(); Shape[] shapes;
  public Box Size(Shape s) { Box b; if (!known.TryGetValue(s, out b)) known[s] = b = Look.Size(s); return b; }
  // Every way to draw it without pages.
  public Shape[] Shapes { get { if (shapes == null) { var r = new List<Shape>();
        if (List) { foreach (double w in new[] { 760, 520, 380, 280 }) for (int c = 1; c <= Math.Max(1, Math.Min(6, Look.Rest)); c++) for (int n = 1; n <= Math.Max(1, Math.Min(3, Look.Going)); n++) foreach (bool side in Look.Rest > 0 && Look.Going > 0 ? new[] { false, true } : new[] { false }) if (side || Look.Rest == 0 || Look.Going == 0 || c % n == 0 && c / n <= 3) r.Add(new Shape { Cols = c, Now = n, Width = w, Side = side }); }
        else if (Card.Fixed) r.Add(new Shape { Width = 760 });
        else foreach (double w in Role == Role.Small ? new[] { 760, 540, 360 } : new[] { 1100, 760, 540, 400 }) r.Add(new Shape { Width = w });
        shapes = r.ToArray(); } return shapes; } }
  // The same with their sizes, without those that another one beats in both directions.
  KeyValuePair<Shape, Box>[] good; public KeyValuePair<Shape, Box>[] Good { get { if (good == null) { var l = Shapes.Select(s => new KeyValuePair<Shape, Box>(s, Size(s))).ToList(); good = l.Where((a, n) => !l.Where((b, m) => m != n && b.Value.W <= a.Value.W && b.Value.H <= a.Value.H && (m < n || b.Value.W < a.Value.W || b.Value.H < a.Value.H)).Any()).ToArray(); } return good; } }
  // A list with pages: the sizes for 1, 2, 3... lines on a page.
  Box[][] paged; public Box[][] Paged { get { return paged ?? (paged = Shapes.Select(s => Enumerable.Range(1, Math.Min(30, (Look.Rest + s.Cols - 1) / s.Cols)).Select(n => { var x = s; x.Rows = n; return Look.Size(x); }).ToArray()).ToArray()); } }
  public void Put(double k, Shape s, Box slot, double alignX, double alignY) { var b = Size(s); K = k; Shape = s; Slot = slot; Count = Look.Count; At = First = new Box(slot.X + (slot.W - b.W * k) * alignX, slot.Y + (slot.H - b.H * k) * alignY, b.W * k, b.H * k); }
}

public class Plan { public string Sign; public List<Item> Shown = new List<Item>(), LeftOut = new List<Item>(); }

public static class Layouts {
  const double Normal = 2;                                    // the scale of "size 1": large enough to read from a bed
  public const double Readable = 2.1;                         // the smallest text of a list: about 8 mm high letters on a 27 inch screen, for reading from 4 metres. More items than fit get pages.
  const double Smallest = 0.5, KeepSimple = 0.75, Side = 54, Gap = 34;
  static readonly double[] Rough = { 4, 2.9, 2.2, 1.65, 1.25, 0.95, 0.7, 0.5 }, Two = { 0.95, 0.5 };

  class Spot { public Item I; public double K, AX = 0.5, AY = 0.5; public Shape S; public Box Slot; }
  class Try { public double Cost; public List<Spot> Spots = new List<Spot>(); }

  // size: how large cards may get, 2 = twice the normal size. before: the last plan, kept while the cards still fit in it, so nothing jumps around.
  public static Plan Solve(ScreenPlace s, List<Item> all, double size, Plan before) {
    string sign = s.W + "x" + s.H + " " + size + " " + string.Join("|", all.Select(i => i.Card.Key));
    if (before != null && before.Sign == sign && before.LeftOut.Count == 0 && Stay(all, before)) return new Plan { Sign = sign, Shown = all };
    // One unit is 1/1080 of the shorter side, so every screen gets the same picture.
    double unit = Math.Min(s.W, s.H) / 1080.0, cap = Normal * size; var free = new Box(Side, Side, s.W / unit - 2 * Side, s.H / unit - 2 * Side);
    var l = all.OrderBy(i => i.Role == Role.Clock ? 0 : 1).ToList(); var leftOut = new List<Item>(); Try best = null;
    while (l.Count > 0) {
      // Lists keep their smallest size as long as there is any way to do so.
      foreach (double need in new[] { Readable, 1.6, 1.2, 0.9, Smallest }) { if (Best(l, free, cap, Math.Min(need, cap), Two, Two, Two) == null) continue;
        // First roughly, then finer around the best.
        best = Best(l, free, cap, Math.Min(need, cap), Rough, Rough, Rough);
        Func<Func<Item, bool>, double[]> near = f => { var p = best.Spots.FirstOrDefault(q => f(q.I)); double k = p == null ? 1 : p.K * 4 / cap; var main = best.Spots.FirstOrDefault(q => q.I.List); return new[] { 1.18, 1.08, 1, 0.92, 0.85 }.Select(q => q * k).Concat(main == null ? new double[0] : new[] { main.K * 4 / cap }).Distinct().Where(q => q <= 4 && q >= Smallest).ToArray(); };
        if (l.Any(i => i.Role == Role.Main || i.Role == Role.Dock)) { var fine = Best(l, free, cap, Math.Min(need, cap), near(i => i.Role == Role.Small), near(i => i.Role == Role.Dock), near(i => i.Role == Role.Clock || i.Role == Role.Small)); if (fine != null && fine.Cost < best.Cost) best = fine; }
        break; }
      if (best != null) break; leftOut.Insert(0, l[l.Count - 1]); l.RemoveAt(l.Count - 1); }   // no room even when tiny: the last one goes
    if (best != null) foreach (var p in best.Spots) p.I.Put(p.K * unit, p.S, new Box(p.Slot.X * unit, p.Slot.Y * unit, p.Slot.W * unit, p.Slot.H * unit), p.AX, p.AY);
    return new Plan { Sign = sign, Shown = l, LeftOut = leftOut }; }

  // A new value or a ticked item leaves everything where it is. Only a card that no longer fits, or that became much smaller, is worth a new layout.
  static bool Stay(List<Item> all, Plan before) {
    foreach (var i in all) { var o = before.Shown.First(q => q.Card.Key == i.Card.Key); var b = i.Size(o.Shape); double w = b.W * o.K, h = b.H * o.K;
      if (w > o.Slot.W + 1 || h > o.Slot.H + 1 || i.Look.Count < o.Count * 0.7 || i.Role == Role.Main && (h < o.First.H * 0.7 || w < o.First.W * 0.6)) return false;
      // Text that starts at the left keeps its left edge; the rest keeps its middle.
      bool left = i.List || i.Role == Role.Dock; double x = left ? o.At.X : o.At.X + (o.At.W - w) / 2, y = left ? o.At.Y : o.At.Y + (o.At.H - h) / 2;
      i.K = o.K; i.Shape = o.Shape; i.Slot = o.Slot; i.First = o.First; i.Count = o.Count; i.At = new Box(Math.Max(o.Slot.X, Math.Min(x, o.Slot.X + o.Slot.W - w)), Math.Max(o.Slot.Y, Math.Min(y, o.Slot.Y + o.Slot.H - h)), w, h); }
    return true; }

  // Small text costs much more than large text wins, so the least readable card decides.
  static double Cost(Item i, double k) { return (i.Role == Role.Main ? 3 : i.Role == Role.Dock ? 2 : i.Role == Role.Small ? 1.3 : 0.35) / k + 1.3 * Math.Max(0, (i.Role == Role.Clock ? 0.9 : 1.5) - k); }

  static Try Best(List<Item> l, Box free, double cap, double need, double[] smallSteps, double[] dockSteps, double[] sideSteps) {
    var clocks = l.Where(i => i.Role == Role.Clock).ToList(); var small = l.Where(i => i.Role == Role.Small).ToList(); var docks = l.Where(i => i.Role == Role.Dock).ToList(); var mains = l.Where(i => i.Role == Role.Main).ToList();
    Func<double[], double[]> real = a => a.Select(q => q * cap / 4).ToArray(); double[] small1 = real(smallSteps), dock1 = real(dockSteps), side1 = real(sideSteps); if (docks.Count + mains.Count == 0) return Few(clocks, small, free, cap); Try best = null;
    fits.Clear();
    // The bars go along the bottom, and compact cards may stand to their left. The rest of the screen is for the others.
    foreach (bool foot in docks.Count > 0 && small.Count > 0 ? new[] { true, false } : new[] { false })
      foreach (double ks in foot ? small1 : new[] { 1.0 }) { var row = foot ? Line(small, ks, free.W * 0.6) : new Row(); if (row == null) continue;
        foreach (double kd in docks.Count > 0 ? dock1 : new[] { 1.0 }) {
          if (foot && Math.Abs(kd / ks - 1) > 0.001) continue; double left = foot ? row.W + Gap * 1.6 : 0; var bars = docks.Count > 0 ? Stack(docks, kd, free.W - left) : new Row(); if (bars == null) continue;
          double h = Math.Max(row.H, bars.H); if (h > free.H) continue; var body = new Box(free.X, free.Y, free.W, free.H - (h > 0 ? h + Gap * 1.3 : 0));
          var others = foot ? new List<Item>() : small; Try t;
          if (mains.Count == 0) t = clocks.Count + others.Count == 0 ? new Try() : body.H < 60 ? null : Few(clocks, others, body, cap); else t = Body(clocks.Concat(others).ToList(), mains, body, cap, need, side1, best == null ? double.MaxValue : best.Cost - Bill(docks, kd) - Bill(foot ? small : null, ks));
          if (t == null) continue; if (!foot && docks.Count > 0 && mains.Count > 0) t.Cost += 0.4 * small.Count(i => !i.Caption);   // compact cards belong beside a bar, not in the way of what there is to read
          var list = t.Spots.FirstOrDefault(p => p.I.List); if (list != null && docks.Count > 0) { t.Cost += 0.8 * Math.Abs(Math.Log(kd / list.K)); foreach (var p in t.Spots) if (p.I.List && Math.Abs(p.Slot.X - free.X) < 1) p.AX = 0; }   // the same text size and the same left edge on the whole screen
          t.Cost += Bill(docks, kd) + Bill(foot ? small : null, ks); if (best != null && t.Cost >= best.Cost) continue;
          double y = free.Y + free.H - h; foreach (var p in row.Spots) t.Spots.Add(new Spot { I = p.I, K = p.K, S = p.S, Slot = new Box(free.X + p.Slot.X, y, p.Slot.W, h) });
          foreach (var p in bars.Spots) t.Spots.Add(new Spot { I = p.I, K = p.K, S = p.S, AX = 0, Slot = new Box(free.X + left, y + (h - bars.H) / 2 + p.Slot.Y, p.Slot.W, p.Slot.H) }); best = t; } }
    return best; }
  static double Bill(List<Item> l, double k) { return l == null ? 0 : l.Sum(i => Cost(i, k)); }

  class Row { public double W, H; public List<Spot> Spots = new List<Spot>(); }
  // Cards beside each other at one scale, each as wide as it likes. Null if that is too wide.
  static Row Line(List<Item> l, double k, double max) {
    foreach (int n in new[] { 0, 1, 2 }) { var r = new Row(); foreach (var i in l) { var s = i.Shapes[Math.Min(n, i.Shapes.Length - 1)]; var b = i.Size(s); r.Spots.Add(new Spot { I = i, K = k, S = s, Slot = new Box(r.W, 0, b.W * k, b.H * k) }); r.W += b.W * k + Gap * 1.6; r.H = Math.Max(r.H, b.H * k); } r.W -= Gap * 1.6; if (r.W <= max) return r; }
    return null; }
  // Bars above each other, over the whole width. One with several bars may put them in columns.
  static Row Stack(List<Item> l, double k, double width) {
    var r = new Row { W = width }; double w = Math.Floor(width / k); if (w < 240) return null;
    foreach (var i in l) { var s = new Shape { Width = w, Exact = true, Cols = 1 }; var b = i.Size(s); for (int c = 2; c <= Math.Min(6, i.Look.Count) && w / c >= 220; c++) { var x = new Shape { Width = w, Exact = true, Cols = c }; var y = i.Size(x); if (y.H < b.H - 1) { s = x; b = y; } }
      if (r.H > 0) r.H += Gap; r.Spots.Add(new Spot { I = i, K = k, S = s, Slot = new Box(0, r.H, width, b.H * k) }); r.H += b.H * k; }
    return r; }

  // The main cards get what the clock and the compact cards leave: above them, beside them, or in the same row.
  static Try Body(List<Item> aux, List<Item> mains, Box r, double cap, double need, double[] scales, double limit) {
    if (aux.Count == 0) return Mains(mains, r, cap, need); Try best = null;
    foreach (double k in scales) { double bill = Bill(aux, k); if (bill >= limit) break;
      foreach (int way in new[] { 0, 1 }) { Box rest; List<Spot> spots;
        if (way == 0) { var line = Line(aux, k, r.W); if (line == null) continue; rest = new Box(r.X, r.Y + line.H + Gap, r.W, r.H - line.H - Gap); spots = line.Spots; double x = r.X + r.W;
          // A clock goes to the right corner, the others start at the left.
          foreach (var p in spots.AsEnumerable().Reverse().Where(p => p.I.Role == Role.Clock)) { x -= p.Slot.W; p.Slot.X = x; x -= Gap; } double x0 = r.X; foreach (var p in spots.Where(p => p.I.Role != Role.Clock)) { p.Slot.X = x0; x0 += p.Slot.W + Gap * 1.6; } foreach (var p in spots) { p.Slot.Y = r.Y; p.Slot.H = line.H; p.AY = 0; } }
        else { spots = null; double w = 0, h = 0; foreach (int n in new[] { 1, 2 }) { spots = new List<Spot>(); w = h = 0; foreach (var i in aux) { var s = i.Shapes[Math.Min(n, i.Shapes.Length - 1)]; var b = i.Size(s); spots.Add(new Spot { I = i, K = k, S = s, Slot = new Box(0, h, 0, b.H * k), AY = 0 }); h += b.H * k + Gap; w = Math.Max(w, b.W * k); } h -= Gap; if (w <= r.W * 0.4) break; }
          if (h > r.H || w > r.W * 0.6) continue; rest = new Box(r.X, r.Y, r.W - w - Gap * 1.6, r.H); double more = spots.Count > 1 ? (r.H - h) / (spots.Count - 1) : 0; int j = 0; foreach (var p in spots) { p.Slot.X = r.X + r.W - w; p.Slot.W = w; p.Slot.Y += r.Y + more * j++; } }
        if (rest.H < 60 || rest.W < 200) continue; var t = Mains(mains, rest, cap, need); if (t == null) continue; t.Cost += bill; if (best == null || t.Cost < best.Cost) { t.Spots.AddRange(spots); best = t; } } }
    return best; }

  // Shares a region among the main cards, in one or more rows. A list gets more room the longer it is. All lists have the same text size.
  static Try Mains(List<Item> l, Box r, double cap, double need) {
    Try best = null;
    for (int rows = 1; rows <= l.Count; rows++) foreach (double lean in l.Count > 1 ? new[] { 0.0, 0.5, 1 } : new[] { 0.0 }) {
      var groups = Enumerable.Range(0, rows).Select(g => l.Skip(g * l.Count / rows).Take((g + 1) * l.Count / rows - g * l.Count / rows).ToList()).ToList(); Func<Item, double> weigh = i => i.List ? Math.Pow(Math.Max(4, i.Look.Going * 2 + i.Look.Rest) / 4.0, lean) : 1;
      double y = r.Y, all = groups.Sum(g => g.Max(weigh)), room = r.H - Gap * (rows - 1); var t = new Try(); bool ok = room > 0;
      foreach (var g in groups) { double h = room * g.Max(weigh) / all, x = r.X, w = r.W - Gap * 2 * (g.Count - 1), sum = g.Sum(weigh); if (w <= 0) ok = false; if (!ok) break;
        foreach (var i in g) { var slot = new Box(x, y, w * weigh(i) / sum, h); var f = Fit(i, slot.W, slot.H, cap, need); if (f == null) { ok = false; break; } t.Spots.Add(new Spot { I = i, K = f.K, S = f.S, Slot = slot }); x += slot.W + Gap * 2; } y += h + Gap; }
      if (!ok) continue; var lists = t.Spots.Where(p => p.I.List).ToList(); if (lists.Count > 1) { foreach (var p in lists) p.AY = 0; double k = lists.Min(p => p.K); foreach (var p in lists) p.K = k; }
      t.Cost = t.Spots.Sum(p => Cost(p.I, p.K) + (p.I.List && p.I.Look.Pages(p.S) > 1 ? 0.2 + 0.4 * p.I.Look.Pages(p.S) : 0)); if (best == null || t.Cost < best.Cost - 1e-9) best = t; }
    return best; }

  [ThreadStatic] static Dictionary<Tuple<Item, int, int>, Spot> memo; static Dictionary<Tuple<Item, int, int>, Spot> fits { get { return memo ?? (memo = new Dictionary<Tuple<Item, int, int>, Spot>()); } }
  // The largest this card can be in a room. A list that would be too small to read is shown page by page instead, with as few pages as possible.
  static Spot Fit(Item i, double w, double h, double cap, double need) {
    w = Math.Floor(w / 12) * 12; h = Math.Floor(h / 6) * 6; var key = Tuple.Create(i, (int)w, (int)h); Spot best; if (fits.TryGetValue(key, out best)) return best;
    foreach (var g in i.Good) { var s = g.Key; var b = g.Value; double k = Math.Min(cap, Math.Min(w / b.W, h / b.H)); if (k >= (i.List ? need : Smallest) && (best == null || k > best.K * 1.02)) best = new Spot { I = i, K = k, S = s }; }
    if (best == null && i.List && i.Look.Rest > 0) { int pages = int.MaxValue; var all = i.Paged;
      for (int n = 0; n < all.Length; n++) { var s = i.Shapes[n]; var b = all[n]; int rows = b.Length; while (rows > 0 && (b[rows - 1].H * need > h || b[rows - 1].W * need > w)) rows--; if (rows == 0) continue;
        // No more lines on a page than this number of pages needs: that leaves room for larger text.
        s.Rows = rows; int p = i.Look.Pages(s); while (s.Rows > 1) { var less = s; less.Rows--; if (i.Look.Pages(less) > p) break; s = less; }
        var z = b[s.Rows - 1]; double k = Math.Min(cap, Math.Min(w / z.W, h / z.H)); if (p < pages || p == pages && k > best.K) { pages = p; best = new Spot { I = i, K = k, S = s }; } } }
    return fits[key] = best; }

  // Nothing much to read: the clock at the top and the others at the bottom, or rows if they get clearly larger that way. Something alone goes in the middle and gets larger, but a line of text stays at the bottom, like a caption.
  static Try Few(List<Item> clocks, List<Item> small, Box r, double cap) {
    var l = clocks.Concat(small).ToList(); double max = l.Count == 1 && clocks.Count == 1 ? cap * 2 : cap; Try best = null;
    for (int n = 0; n < 3; n++) { var s = l.Select(i => i.Shapes[Math.Min(n, i.Shapes.Length - 1)]).ToList(); var b = l.Select((i, j) => i.Size(s[j])).ToList();
      double k = Math.Min(max, Math.Min(b.Min(q => r.W / q.W), (r.H - Gap * (l.Count - 1)) / b.Sum(q => q.H))); if (k < Smallest || best != null && k < best.Spots[0].K * 1.15) continue;
      var t = new Try(); double y = r.Y, room = r.H - k * b.Sum(q => q.H) - Gap * (l.Count - 1); if (l.Count == 1 && !l[0].Caption) y += room / 2;
      for (int x = 0; x < l.Count; x++) { if (l[x].Role != Role.Clock && (x == 0 ? l.Count > 1 || l[x].Caption : l[x - 1].Role == Role.Clock)) y += room; t.Spots.Add(new Spot { I = l[x], K = k, S = s[x], Slot = new Box(r.X, y, r.W, b[x].H * k) }); y += b[x].H * k + Gap; }
      best = t; }
    double simple = best == null ? 0 : best.Spots[0].K;
    for (int rows = 1; rows < l.Count; rows++) for (int n = 0; n < 3; n++) { var g = Enumerable.Range(0, rows).Select(q => l.Skip(q * l.Count / rows).Take((q + 1) * l.Count / rows - q * l.Count / rows).ToList()).ToList(); Func<Item, Shape> shape = i => i.Shapes[Math.Min(n, i.Shapes.Length - 1)];
      double k = Math.Min(cap, Math.Min(g.Min(q => (r.W - Gap * 2 * (q.Count - 1)) / q.Sum(i => i.Size(shape(i)).W)), (r.H - Gap * (rows - 1)) / g.Sum(q => q.Max(i => i.Size(shape(i)).H)))); if (k < Smallest || k * KeepSimple <= simple) continue;
      var t = new Try(); double left = (r.H - Gap * (rows - 1) - k * g.Sum(q => q.Max(i => i.Size(shape(i)).H))) / rows, y = r.Y;
      foreach (var q in g) { double h = k * q.Max(i => i.Size(shape(i)).H) + left, x = r.X, spare = (r.W - Gap * 2 * (q.Count - 1) - k * q.Sum(i => i.Size(shape(i)).W)) / q.Count; foreach (var i in q) { double w = k * i.Size(shape(i)).W + spare; t.Spots.Add(new Spot { I = i, K = k, S = shape(i), Slot = new Box(x, y, w, h) }); x += w + Gap * 2; } y += h + Gap; }
      best = t; simple = k / KeepSimple; }
    if (best != null) best.Cost = best.Spots.Sum(p => Cost(p.I, p.K)); return best; }
}
