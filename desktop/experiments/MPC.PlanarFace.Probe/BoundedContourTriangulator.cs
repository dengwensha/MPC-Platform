namespace MPC.PlanarFace.Probe;

// Experimental numeric boundary only. No canonical mutation, STEP or renderer dependency.
// Indices refer to the original concatenated outer/inner vertices. Output is CCW in XY.
public readonly record struct ContourPoint(double X, double Y);

public static class BoundedContourTriangulator
{
    public const int MaxVertices = 32;
    public const int MaxHoles = 3;
    private const double Epsilon = 1e-12; // dimensionless after local span normalization

    public static int[] Create(ReadOnlySpan<ContourPoint> outer,
        ReadOnlySpan<ContourPoint> hole = default, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Require(outer.Length >= 3 && outer.Length <= MaxVertices &&
            (hole.IsEmpty || hole.Length >= 3) && hole.Length <= MaxVertices - outer.Length,
            "CONTOUR_BUDGET");
        return CreateWithHoles(outer, hole.IsEmpty ? Array.Empty<ContourPoint[]>() : new[]{hole.ToArray()},
            cancellationToken);
    }

    // Preserve the original single-hole API and index order. Each inner loop
    // is a strictly disjoint exclusion, not a nested island or a repair request.
    public static int[] CreateWithHoles(ReadOnlySpan<ContourPoint> outer,
        IReadOnlyList<ContourPoint[]> holes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(holes);
        Require(outer.Length >= 3 && outer.Length <= MaxVertices && holes.Count <= MaxHoles,
            "CONTOUR_BUDGET");
        int total = outer.Length;
        var ranges = new List<(int Start,int Count)>(holes.Count);
        foreach (var hole in holes)
        {
            int length=hole?.Length??0;
            Require(length >= 3 && length <= MaxVertices-total,"CONTOUR_BUDGET");
            ranges.Add((total,length));
            total += length;
        }
        // Copy before processing; preserve original index order even for reversed winding.
        var p = new ContourPoint[total];
        outer.CopyTo(p);
        for (int i=0;i<ranges.Count;i++)
            holes[i].AsSpan().CopyTo(p.AsSpan(ranges[i].Start));
        Require(p.All(q => double.IsFinite(q.X) && double.IsFinite(q.Y) &&
            Math.Abs(q.X) <= 1e6 && Math.Abs(q.Y) <= 1e6), "CONTOUR_COORDINATE");
        double ox = p.Min(q => q.X), oy = p.Min(q => q.Y);
        double span = Math.Max(p.Max(q => q.X) - ox, p.Max(q => q.Y) - oy);
        Require(span >= 1e-8, "CONTOUR_SCALE");
        for (int i = 0; i < p.Length; i++)
            p[i] = new((p[i].X - ox) / span, (p[i].Y - oy) / span);
        int n = p.Length, m = outer.Length;
        var boundary = new HashSet<(int, int)>();
        void AddLoop(int start, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int a = start + i, b = start + (i + 1) % count, c = start + (i + 2) % count;
                boundary.Add(Key(a, b));
                Require(Math.Abs(Cross(p[a], p[b], p[c])) > Epsilon, "CONTOUR_COLLINEAR_TURN");
            }
        }
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                Require(DistanceSquared(p[i], p[j]) > Epsilon * Epsilon, "CONTOUR_DUPLICATE");
        AddLoop(0, m);
        foreach (var (start,count) in ranges) AddLoop(start,count);
        var border = boundary.OrderBy(e => e.Item1).ThenBy(e => e.Item2).ToArray();
        for (int i = 0; i < border.Length; i++)
            for (int j = i + 1; j < border.Length; j++)
            {
                var (a,b) = border[i]; var (c,d) = border[j];
                if (a == c || a == d || b == c || b == d) continue;
                Require(!Intersects(p[a], p[b], p[c], p[d]), "CONTOUR_INTERSECTION");
            }
        for (int i = m; i < n; i++)
            Require(Location(p[i], p, 0, m) == 1, "CONTOUR_HOLE_OUTSIDE");
        // Boundary crossing/touching was rejected above. Now reject containment
        // between inner loops as well (nested holes are not this face domain).
        for (int i=0;i<ranges.Count;i++)
            for (int j=i+1;j<ranges.Count;j++)
            {
                var a=ranges[i]; var b=ranges[j];
                Require(Location(p[a.Start],p,b.Start,b.Count)==-1 &&
                    Location(p[b.Start],p,a.Start,a.Count)==-1,"CONTOUR_HOLE_OVERLAP");
            }
        double area = Math.Abs(Area2(p, 0, m)) -
            ranges.Sum(r=>Math.Abs(Area2(p,r.Start,r.Count)));
        Require(area > Epsilon, "CONTOUR_AREA");
        bool InDomain(ContourPoint q) => Location(q, p, 0, m) == 1 &&
            ranges.All(r=>Location(q,p,r.Start,r.Count)==-1);

        // Greedy maximal non-crossing chords between original boundary vertices.
        // Bounded O(n^4) experiment; intentionally no Steiner points or healing.
        var graph = new HashSet<(int, int)>(boundary);
        var candidates = new List<(double Length, int A, int B)>();
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                if (!boundary.Contains((i,j)))
                    candidates.Add((DistanceSquared(p[i],p[j]), i, j));
        foreach (var (_, a, b) in candidates.OrderBy(e => e.Length).ThenBy(e => e.A).ThenBy(e => e.B))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!InDomain(new((p[a].X + p[b].X)/2, (p[a].Y + p[b].Y)/2))) continue;
            if (Enumerable.Range(0,n).Any(i => i != a && i != b && OnSegment(p[a],p[b],p[i]))) continue;
            if (graph.Any(e => e.Item1 != a && e.Item1 != b && e.Item2 != a && e.Item2 != b &&
                Intersects(p[a],p[b],p[e.Item1],p[e.Item2]))) continue;
            graph.Add((a,b));
        }

        var triangles = new List<int>();
        var uses = new Dictionary<(int,int), (int Count, int Sign)>();
        double sum = 0;
        void Use(int a, int b)
        {
            var key = Key(a,b);
            uses.TryGetValue(key, out var value);
            uses[key] = (value.Count + 1, value.Sign + (a < b ? 1 : -1));
        }
        for (int a = 0; a < n; a++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int b = a+1; b < n; b++)
                for (int c = b+1; c < n; c++)
                {
                    if (!graph.Contains((a,b)) || !graph.Contains((a,c)) || !graph.Contains((b,c))) continue;
                    double cross = Cross(p[a],p[b],p[c]);
                    if (Math.Abs(cross) <= Epsilon) continue;
                    int v = cross > 0 ? b : c, w = cross > 0 ? c : b;
                    if (!InDomain(new((p[a].X+p[v].X+p[w].X)/3, (p[a].Y+p[v].Y+p[w].Y)/3))) continue;
                    if (Enumerable.Range(0,n).Any(i => i != a && i != v && i != w &&
                        Cross(p[a],p[v],p[i]) >= -Epsilon && Cross(p[v],p[w],p[i]) >= -Epsilon &&
                        Cross(p[w],p[a],p[i]) >= -Epsilon)) continue;
                    triangles.AddRange([a,v,w]);
                    sum += Math.Abs(cross);
                    Use(a,v); Use(v,w); Use(w,a);
                }
        }
        // Publish all-or-nothing. A near-degenerate/unsupported graph must not
        // drop the hole, a boundary segment, or part of the face.
        Require(triangles.Count / 3 == n - 2 + 2*ranges.Count, "CONTOUR_INCOMPLETE");
        Require(border.All(e => uses.TryGetValue(e, out var u) && u.Count == 1) &&
            uses.All(e => boundary.Contains(e.Key) ? e.Value.Count == 1 :
                e.Value.Count == 2 && e.Value.Sign == 0), "CONTOUR_INCIDENCE");
        Require(Math.Abs(sum - area) <= Epsilon * n, "CONTOUR_COVERAGE");
        cancellationToken.ThrowIfCancellationRequested();
        return triangles.ToArray();
    }

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new ArgumentException(code);
    }
    private static (int,int) Key(int a, int b) => a < b ? (a,b) : (b,a);
    private static double Cross(ContourPoint a, ContourPoint b, ContourPoint c) =>
        (b.X-a.X)*(c.Y-a.Y) - (b.Y-a.Y)*(c.X-a.X);
    private static double DistanceSquared(ContourPoint a, ContourPoint b) =>
        (a.X-b.X)*(a.X-b.X) + (a.Y-b.Y)*(a.Y-b.Y);
    private static bool OnSegment(ContourPoint a, ContourPoint b, ContourPoint q) =>
        Math.Abs(Cross(a,b,q)) <= Epsilon &&
        q.X >= Math.Min(a.X,b.X)-Epsilon && q.X <= Math.Max(a.X,b.X)+Epsilon &&
        q.Y >= Math.Min(a.Y,b.Y)-Epsilon && q.Y <= Math.Max(a.Y,b.Y)+Epsilon;
    private static int Sign(double q) => q > Epsilon ? 1 : q < -Epsilon ? -1 : 0;
    private static bool Intersects(ContourPoint a, ContourPoint b, ContourPoint c, ContourPoint d) =>
        OnSegment(a,b,c) || OnSegment(a,b,d) || OnSegment(c,d,a) || OnSegment(c,d,b) ||
        (Sign(Cross(a,b,c))*Sign(Cross(a,b,d)) < 0 && Sign(Cross(c,d,a))*Sign(Cross(c,d,b)) < 0);
    // -1 outside, 0 boundary, +1 strictly inside.
    private static int Location(ContourPoint q, ContourPoint[] p, int start, int count)
    {
        bool inside = false;
        for (int i = 0; i < count; i++)
        {
            var a = p[start+i]; var b = p[start+(i+1)%count];
            if (OnSegment(a,b,q)) return 0;
            if ((a.Y > q.Y) != (b.Y > q.Y) &&
                q.X < a.X + (q.Y-a.Y)*(b.X-a.X)/(b.Y-a.Y)) inside = !inside;
        }
        return inside ? 1 : -1;
    }
    private static double Area2(ContourPoint[] p, int start, int count)
    {
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            var a = p[start+i]; var b = p[start+(i+1)%count];
            sum += a.X*b.Y - a.Y*b.X;
        }
        return sum;
    }
}
