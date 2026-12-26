using System.Runtime.CompilerServices;
using System.Windows.Threading;

// Body instances are immutable snapshots. Keep only weak references to WPF meshes
// so undo history does not retain large, unused GPU display buffers.
sealed class DisplayGeometry
{
    static readonly ConditionalWeakTable<Body, DisplayGeometry> cache = new();
    public static DisplayGeometry For(Body body) => cache.GetValue(body, static _ => new DisplayGeometry());
    WeakReference<MeshGeometry3D> surface, outline;
    double outlineSpan;
    public MeshGeometry3D Surface(Body body)
    {
        if (surface != null && surface.TryGetTarget(out var existing)) return existing;
        var points = new Point3DCollection(body.XYZ.Length / 3);
        var xyz = body.XYZ;
        for (int i = 0; i < xyz.Length; i += 3) points.Add(new Point3D(xyz[i], xyz[i + 1], xyz[i + 2]));
        var mesh = new MeshGeometry3D { Positions = points, TriangleIndices = new Int32Collection(body.Indices) };
        mesh.Freeze(); surface = new(mesh); return mesh;
    }
    public MeshGeometry3D Outline(Body body, double span, HashSet<int> selected)
    {
        if (selected == null && outlineSpan == span && outline != null && outline.TryGetTarget(out var existing)) return existing;
        var mesh = BuildEdges(body, span, selected);
        if (selected == null && mesh != null) { outlineSpan = span; outline = new(mesh); }
        return mesh;
    }

    // Open CASCADE can emit the same topological edge for adjacent faces.
    // Share exact duplicate strokes only. The original selectable indices stay intact.
    sealed class PolylineComparer : IEqualityComparer<double[]>
    {
        public bool Equals(double[] a, double[] b) => a.AsSpan().SequenceEqual(b);
        public int GetHashCode(double[] line) => HashCode.Combine(line.Length, line[0], line[1], line[2], line[^3], line[^2], line[^1], line[line.Length / 2]);
    }
    static MeshGeometry3D BuildEdges(Body body, double span, HashSet<int> selected)
    {
        var seen = new HashSet<double[]>(new PolylineComparer());
        var points = new Point3DCollection(); var indices = new Int32Collection();
        double r = span * (selected == null ? .0021 : .0055);
        var lines = body.Edges;
        for (int i = 0; i < lines.Length; i++)
        {
            if (selected != null && !selected.Contains(i)) continue;
            var line = lines[i];
            if (line.Length < 6 || !seen.Add(line)) continue;
            if (points.Count > 240000) break;
            for (int j = 3; j < line.Length; j += 3)
            {
                Point3D a = new(line[j - 3], line[j - 2], line[j - 1]), b = new(line[j], line[j + 1], line[j + 2]);
                var n = b - a; if (n.Length < 1e-10) continue; n.Normalize();
                var u = Vector3D.CrossProduct(n, Math.Abs(n.Z) < .9 ? new(0, 0, 1) : new Vector3D(1, 0, 0)); u.Normalize(); u *= r;
                var v = Vector3D.CrossProduct(n, u);
                int start = points.Count;
                points.Add(a + u); points.Add(b + u); points.Add(a + v); points.Add(b + v);
                points.Add(a - u); points.Add(b - u); points.Add(a - v); points.Add(b - v);
                for (int k = 0; k < 8; k += 2)
                {
                    int h = start + k, l = start + (k + 2) % 8;
                    indices.Add(h); indices.Add(l); indices.Add(l + 1);
                    indices.Add(h); indices.Add(l + 1); indices.Add(h + 1);
                }
            }
        }
        if (points.Count == 0) return null;
        var result = new MeshGeometry3D { Positions = points, TriangleIndices = indices };
        result.Freeze(); return result;
    }

    // kernel.py appends a contiguous run of triangles per face, in vertex order.
    public static int FirstTriangle(int[] indices, int firstVertex)
    {
        int lo = 0, hi = indices.Length / 3;
        while (lo < hi)
        {
            int m = (lo + hi) / 2;
            if (indices[3 * m] < firstVertex) lo = m + 1; else hi = m;
        }
        return lo * 3;
    }
    public static MeshGeometry3D Face(Body body, FaceInfo face, Point3DCollection points)
    {
        int start = FirstTriangle(body.Indices, face.Start), end = FirstTriangle(body.Indices, face.End);
        var mesh = new MeshGeometry3D { Positions = points, TriangleIndices = new Int32Collection(body.Indices[start..end]) };
        mesh.Freeze(); return mesh;
    }
}

// Expensive edge tubes are decorative. Keep the solid and selected edges in
// the viewport during navigation, restoring full detail as soon as motion ends.
sealed class EdgeLayer
{
    ModelVisual3D visual = new();
    readonly DispatcherTimer idle = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(135) };
    public Model3DGroup Group { get; private set; } = new();
    public bool Heavy { get; private set; }
    public bool Moving => Heavy && visual.Content == null;
    public EdgeLayer()
    {
        idle.Tick += (_, _) => Restore();
    }
    public void Attach(Viewport3D viewport)
    {
        idle.Stop();
        Heavy = Group.Children.OfType<GeometryModel3D>().Sum(x => (long)((MeshGeometry3D)x.Geometry).TriangleIndices.Count) >= 18000;
        visual.Content = Group;
        if (Group.Children.Count > 0) viewport.Children.Add(visual);
    }
    public void Reset() { idle.Stop(); visual = new(); Group = new(); Heavy = false; }
    public void Navigate(bool wheel = false)
    {
        if (!Heavy) return;
        if (!Moving) visual.Content = null;
        if (idle.IsEnabled) idle.Stop();
        if (wheel) idle.Start();
    }
    public void Restore()
    {
        idle.Stop();
        if (Moving) visual.Content = Group;
    }
}
