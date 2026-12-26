// Weld repeated STL and per-face CAD vertices before testing topology.
class MeshCheck
{
    public readonly TriMesh Mesh;
    public readonly Point3D[] V;
    public readonly int[] F;
    public readonly Vector3D[] Normals;
    public readonly double[] Area;
    public readonly bool[] Flip;
    public readonly HashSet<int> Bad = new(), Overhang = new(), Thin = new();
    public readonly List<(int a, int b)> Open = new(), Creases = new();
    public int NonManifold, Reversed, Degenerate, Duplicate, Intersections, Shells;
    public double Volume, MinWall = double.PositiveInfinity, Unsupported;
    public Rect3D Bounds;
    public bool Printable => Open.Count == 0 && NonManifold + Reversed + Degenerate + Duplicate + Intersections == 0 && Volume > 1e-10;
    static Vector3D Cross(Vector3D a, Vector3D b) => Vector3D.CrossProduct(a, b);
    static double Dot(Vector3D a, Vector3D b) => Vector3D.DotProduct(a, b);
    static TriMesh Weld(TriMesh source, out int degenerate, out int duplicate, double cell = 1e-6)
    {
        source.Validate(); degenerate = duplicate = 0;
        var points = new List<Point3D>(); var tris = new List<int>(); var map = new Dictionary<(long, long, long), int>(); var seen = new HashSet<(int, int, int)>();
        int Id(int i)
        {
            var p = source.Vertex(i);
            var key = ((long)Math.Round(p.X / cell), (long)Math.Round(p.Y / cell), (long)Math.Round(p.Z / cell));
            if (!map.TryGetValue(key, out int n)) { n = points.Count; map[key] = n; points.Add(p); }
            return n;
        }
        for (int i = 0; i < source.Faces.Length; i += 3)
        {
            int a = Id(source.Faces[i]), b = Id(source.Faces[i + 1]), c = Id(source.Faces[i + 2]);
            if (a == b || b == c || a == c || Cross(points[b] - points[a], points[c] - points[a]).LengthSquared < 1e-20) { degenerate++; continue; }
            int lo = Math.Min(a, Math.Min(b, c)), hi = Math.Max(a, Math.Max(b, c));
            if (!seen.Add((lo, a + b + c - lo - hi, hi))) { duplicate++; continue; }
            tris.Add(a); tris.Add(b); tris.Add(c);
        }
        if (tris.Count == 0) throw new InvalidDataException("Празна мрежа / Empty mesh");
        var used = tris.Distinct().ToArray(); int[] remap = new int[points.Count]; for (int i = 0; i < used.Length; i++) remap[used[i]] = i;
        return TriMesh.From(used.Select(i => points[i]), tris.Select(i => remap[i]).ToArray());
    }
    readonly Point3D[] centers;
    readonly Rect3D[] boxes;
    readonly int[] order;
    readonly double[] signed;
    long effort;
    record Node(Rect3D Box, int Start, int End, Node Left = null, Node Right = null);
    Node Split(int start, int end)
    {
        var box = Rect3D.Empty;
        for (int n = start; n < end; n++) box.Union(boxes[order[n]]);
        if (end - start <= 10) return new(box, start, end);
        int axis = box.SizeX >= box.SizeY && box.SizeX >= box.SizeZ ? 0 : box.SizeY >= box.SizeZ ? 1 : 2;
        double Coord(int i) => axis == 0 ? centers[i].X : axis == 1 ? centers[i].Y : centers[i].Z;
        Array.Sort(order, start, end - start, Comparer<int>.Create((i, j) => Coord(i).CompareTo(Coord(j))));
        int mid = (start + end) / 2; return new(box, start, end, Split(start, mid), Split(mid, end));
    }
    public MeshCheck(TriMesh input, double angle = 45, double wall = .8)
    {
        Mesh = Weld(input, out Degenerate, out Duplicate); V = Mesh.Points(); F = Mesh.Faces;
        int n = Mesh.Count; Normals = new Vector3D[n]; Area = new double[n]; Flip = new bool[n]; centers = new Point3D[n]; boxes = new Rect3D[n]; signed = new double[n]; order = Enumerable.Range(0, n).ToArray();
        Bounds = Rect3D.Empty; foreach (var p in V) Bounds.Union(p);
        var edges = new Dictionary<(int, int), List<(int id, int a, int b)>>();
        var neighbors = new List<(int id, bool same)>[n];
        for (int i = 0; i < n; i++)
        {
            neighbors[i] = new(3);
            var a = V[F[i * 3]]; var b = V[F[i * 3 + 1]]; var c = V[F[i * 3 + 2]];
            Vector3D normal = Cross(b - a, c - a); Area[i] = normal.Length / 2; Normals[i] = normal / normal.Length;
            signed[i] = Dot(a - V[0], normal) / 6;
            centers[i] = a + ((b - a) + (c - a)) / 3;
            var box = new Rect3D(a, new Size3D(0, 0, 0)); box.Union(b); box.Union(c); boxes[i] = box;
            for (int j = 0; j < 3; j++)
            {
                int x = F[i * 3 + j], y = F[i * 3 + (j + 1) % 3]; var key = (Math.Min(x, y), Math.Max(x, y));
                if (!edges.TryGetValue(key, out var list)) edges[key] = list = new(2);
                list.Add((i, x, y));
            }
        }
        foreach (var pair in edges.Values)
        {
            var p = pair[0];
            if (pair.Count == 1) { Open.Add((p.a, p.b)); Bad.Add(p.id); }
            else if (pair.Count > 2) { NonManifold++; foreach (var edge in pair) Bad.Add(edge.id); }
            else
            {
                var q = pair[1]; bool same = p.a == q.a;
                if (Dot(Normals[p.id], Normals[q.id]) < .9 && Creases.Count < 16000) Creases.Add((p.a, p.b));
                neighbors[p.id].Add((q.id, same)); neighbors[q.id].Add((p.id, same));
            }
        }
        bool[] visited = new bool[n]; var pending = new Queue<int>(); var group = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (visited[i]) continue;
            Shells++; visited[i] = true; pending.Enqueue(i); group.Clear(); double vol = 0;
            while (pending.TryDequeue(out int k))
            {
                group.Add(k); vol += Flip[k] ? -signed[k] : signed[k];
                foreach (var (id, same) in neighbors[k])
                {
                    bool next = Flip[k] ^ same;
                    if (!visited[id]) { Flip[id] = next; visited[id] = true; pending.Enqueue(id); }
                    else if (Flip[id] != next) { NonManifold++; Bad.Add(k); }
                }
            }
            if (vol < 0) foreach (int k in group) Flip[k] = !Flip[k];
            Volume += Math.Abs(vol);
        }
        for (int i = 0; i < n; i++)
        {
            if (Flip[i]) { Reversed++; Bad.Add(i); Normals[i] = -Normals[i]; }
            if (Normals[i].Z < -Math.Sin(angle * Math.PI / 180) - 1e-7 && centers[i].Z > Bounds.Z + .001) { Overhang.Add(i); Unsupported += Area[i]; }
        }
        var tree = Split(0, n);
        for (int i = 0; i < n; i++) Collisions(i, tree);
        if (Open.Count == 0 && NonManifold == 0)
        {
            int step = Math.Max(1, (n + 11999) / 12000);
            for (int i = 0; i < n; i += step)
            {
                double t = double.PositiveInfinity;
                Cast(i, tree, centers[i], -Normals[i], ref t);
                if (t < wall - 1e-6) Thin.Add(i);
                MinWall = Math.Min(MinWall, t);
            }
        }
    }
    void Budget() { if (++effort > 18000000) throw new InvalidDataException("Сложна мрежа / Analysis limit"); }
    static bool Slab(double p, double d, double a, double b, ref double near, ref double far)
    {
        if (Math.Abs(d) < 1e-14) return p >= a - 1e-7 && p <= b + 1e-7;
        double x = (a - p) / d, y = (b - p) / d; near = Math.Max(near, Math.Min(x, y)); far = Math.Min(far, Math.Max(x, y)); return near <= far + 1e-8;
    }
    void Cast(int i, Node node, Point3D p, Vector3D d, ref double closest)
    {
        var b = node.Box; double near = 0, far = closest;
        if (!Slab(p.X, d.X, b.X, b.X + b.SizeX, ref near, ref far) || !Slab(p.Y, d.Y, b.Y, b.Y + b.SizeY, ref near, ref far) || !Slab(p.Z, d.Z, b.Z, b.Z + b.SizeZ, ref near, ref far)) return;
        if (node.Left != null) { Cast(i, node.Left, p, d, ref closest); Cast(i, node.Right, p, d, ref closest); return; }
        for (int j = node.Start; j < node.End; j++)
        {
            Budget(); int k = order[j]; if (k == i) continue;
            var a = V[F[3 * k]]; var e1 = V[F[3 * k + 1]] - a; var e2 = V[F[3 * k + 2]] - a; var h = Cross(d, e2); double det = Dot(e1, h);
            if (Math.Abs(det) < 1e-12) continue;
            var v = p - a; double x = Dot(v, h) / det; if (x < -1e-7 || x > 1.0000001) continue;
            var q = Cross(v, e1); double y = Dot(d, q) / det; if (y < -1e-7 || x + y > 1.0000001) continue;
            double distance = Dot(e2, q) / det; if (distance > 1e-6 && distance < closest) closest = distance;
        }
    }
    void Collisions(int i, Node node)
    {
        if (!node.Box.IntersectsWith(boxes[i])) return;
        if (node.Left != null) { Collisions(i, node.Left); Collisions(i, node.Right); return; }
        for (int n = node.Start; n < node.End; n++)
        {
            Budget(); int j = order[n]; if (j <= i || !boxes[i].IntersectsWith(boxes[j])) continue;
            if (Overlap(i * 3, j * 3)) { Intersections++; Bad.Add(i); Bad.Add(j); }
        }
    }
    bool Overlap(int i, int j)
    {
        for (int k = 0; k < 3; k++) for (int l = 0; l < 3; l++) if (F[i + k] == F[j + l]) return false;
        var a = V[F[i]]; var b = V[F[i + 1]]; var c = V[F[i + 2]]; var p = V[F[j]]; var q = V[F[j + 1]]; var r = V[F[j + 2]];
        bool Separate(Vector3D axis)
        {
            if (axis.LengthSquared < 1e-24) return false;
            double x = Dot(axis, b - a), y = Dot(axis, c - a), u = Dot(axis, p - a), v = Dot(axis, q - a), w = Dot(axis, r - a);
            double epsilon = 1e-8 * axis.Length;
            return Math.Max(0, Math.Max(x, y)) + epsilon < Math.Min(u, Math.Min(v, w)) || Math.Min(0, Math.Min(x, y)) - epsilon > Math.Max(u, Math.Max(v, w));
        }
        var na = Normals[i / 3]; var nb = Normals[j / 3];
        if (Separate(na) || Separate(nb)) return false;
        Span<Vector3D> first = stackalloc Vector3D[] { b - a, c - b, a - c };
        Span<Vector3D> second = stackalloc Vector3D[] { q - p, r - q, p - r };
        foreach (var edge in first)
        {
            if (Separate(Cross(na, edge))) return false;
            foreach (var other in second) if (Separate(Cross(edge, other))) return false;
        }
        foreach (var edge in second) if (Separate(Cross(nb, edge))) return false;
        return true;
    }
    public TriMesh Repair()
    {
        var f = F.ToList();
        for (int i = 0; i < Mesh.Count; i++) if (Flip[i]) (f[i * 3 + 1], f[i * 3 + 2]) = (f[i * 3 + 2], f[i * 3 + 1]);
        // Patch only simple convex planar loops. Other borders remain flagged.
        var links = new Dictionary<int, List<int>>();
        foreach (var (a, b) in Open)
        {
            if (!links.ContainsKey(a)) links[a] = [];
            if (!links.ContainsKey(b)) links[b] = [];
            links[a].Add(b); links[b].Add(a);
        }
        var visited = new HashSet<int>();
        foreach (int start in links.Keys)
        {
            if (visited.Contains(start)) continue;
            var loop = new List<int>(); int prev = -1, current = start;
            while (visited.Add(current) && links[current].Count == 2 && loop.Count < 128)
            {
                loop.Add(current); int next = links[current][0] == prev ? links[current][1] : links[current][0]; prev = current; current = next;
            }
            if (current != start || loop.Count < 3) continue;
            Vector3D normal = new(); bool convex = true;
            for (int k = 0; k < loop.Count; k++)
            {
                var a = V[loop[k]]; var b = V[loop[(k + 1) % loop.Count]]; var c = V[loop[(k + 2) % loop.Count]];
                var local = Cross(b - a, c - b); if (local.Length < 1e-10) { convex = false; break; }
                local.Normalize();
                if (k == 0) normal = local; else if (Dot(normal, local) < .999999) convex = false;
            }
            if (!convex) continue;
            for (int k = 1; k + 1 < loop.Count; k++) f.AddRange([start, loop[k], loop[k + 1]]);
        }
        var fixedMesh = new MeshCheck(new(Mesh.XYZ, f.ToArray())); var result = fixedMesh.F.ToArray();
        for (int i = 0; i < fixedMesh.Mesh.Count; i++) if (fixedMesh.Flip[i]) (result[3 * i + 1], result[3 * i + 2]) = (result[3 * i + 2], result[3 * i + 1]);
        return new(fixedMesh.Mesh.XYZ, result);
    }
    public TriMesh Reduce(double cell)
    {
        if (!(cell > 0 && cell <= 1000)) throw new InvalidDataException("mm");
        return Weld(Mesh, out _, out _, cell);
    }
}

