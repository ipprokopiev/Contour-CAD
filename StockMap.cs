// Z at each sample is stock-relative, measured from the upper face (zero).
class StockMap
{
    public readonly int NX, NY;
    public readonly double DX, DY;
    public readonly double[] Level, Target;
    public int GougeAt { get; private set; } = -1;
    public double Removed { get; private set; }
    readonly double radius;
    readonly List<(int i, double z)[]> changes = [];
    long work, updates;
    const int MaxCells = 100_000_000;
    public StockMap(CamJob j, Body target)
    {
        var spacing = Math.Max(j.Width, j.Height) / 240;
        NX = Math.Max(4, (int)Math.Ceiling(j.Width / spacing)); NY = Math.Max(4, (int)Math.Ceiling(j.Height / spacing));
        DX = j.Width / NX; DY = j.Height / NY; radius = j.Diameter / 2;
        Level = new double[NX * NY];
        if (target == null) return;
        Target = Enumerable.Repeat(-j.Thickness, NX * NY).ToArray();
        var bounds = target.Bounds;
        double ox = (j.Width - bounds[0] - bounds[3]) / 2, oy = (j.Height - bounds[1] - bounds[4]) / 2;
        Point3D At(int id)
        {
            int n = target.Indices[id] * 3; var xyz = target.XYZ;
            return new((xyz[n] + ox) / DX - .5, (xyz[n + 1] + oy) / DY - .5, xyz[n + 2] - bounds[5] - j.Top);
        }
        for (int i = 0; i < target.Indices.Length; i += 3)
        {
            var a = At(i); var b = At(i + 1); var c = At(i + 2); var u = b - a; var v = c - a;
            double det = u.X * v.Y - u.Y * v.X;
            if (Math.Abs(det) < 1e-10) continue;
            int left = Math.Max(0, (int)Math.Ceiling(Math.Min(a.X, Math.Min(b.X, c.X)))), right = Math.Min(NX - 1, (int)Math.Floor(Math.Max(a.X, Math.Max(b.X, c.X))));
            int bottom = Math.Max(0, (int)Math.Ceiling(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), top = Math.Min(NY - 1, (int)Math.Floor(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            if (right < left || top < bottom) continue;
            Budget((right - left + 1) * (top - bottom + 1));
            for (int y = bottom; y <= top; y++) for (int x = left; x <= right; x++)
                {
                    double p = ((x - a.X) * v.Y - (y - a.Y) * v.X) / det, q = (u.X * (y - a.Y) - u.Y * (x - a.X)) / det;
                    if (p >= -1e-8 && q >= -1e-8 && p + q <= 1.00000001)
                    {
                        int cell = y * NX + x; Target[cell] = Math.Max(Target[cell], a.Z + p * u.Z + q * v.Z);
                    }
                }
        }
    }
    void Budget(int n) { work += n; if (work > MaxCells || updates > 3000000) throw new InvalidDataException("Сложна симулация / Simulation budget exceeded"); }
    public static double Distance2(double x, double y, Motion m)
    {
        double u = m.B.X - m.A.X, v = m.B.Y - m.A.Y, l = u * u + v * v;
        x -= m.A.X; y -= m.A.Y;
        double f = l > 0 ? Math.Clamp((x * u + y * v) / l, 0, 1) : 0;
        x -= u * f; y -= v * f; return x * x + y * y;
    }
    public void Cut(Motion m, int index)
    {
        if (m.Rapid || m.B.Z >= 0 || m.B.Z > m.A.Z) { changes.Add([]); return; }
        int left = Math.Max(0, (int)Math.Floor((Math.Min(m.A.X, m.B.X) - radius) / DX));
        int right = Math.Min(NX - 1, (int)Math.Floor((Math.Max(m.A.X, m.B.X) + radius) / DX));
        int low = Math.Max(0, (int)Math.Floor((Math.Min(m.A.Y, m.B.Y) - radius) / DY));
        int high = Math.Min(NY - 1, (int)Math.Floor((Math.Max(m.A.Y, m.B.Y) + radius) / DY));
        Budget(Math.Max(0, right - left + 1) * Math.Max(0, high - low + 1));
        var delta = new List<(int, double)>();
        for (int y = low; y <= high; y++) for (int x = left; x <= right; x++)
            {
                int cell = y * NX + x;
                if (Level[cell] <= m.B.Z || Distance2((x + .5) * DX, (y + .5) * DY, m) > radius * radius) continue;
                Removed += DX * DY * (Level[cell] - m.B.Z); Level[cell] = m.B.Z;
                if (Target != null && GougeAt < 0 && Target[cell] - m.B.Z > .03) GougeAt = index;
                delta.Add((cell, m.B.Z)); updates++;
            }
        changes.Add(delta.ToArray());
    }
    public double[] AtMove(int count, double fraction = 1, Motion current = null)
    {
        if (fraction < 1 && count > 0 && current != null)
        {
            var sample = AtMove(count - 1);
            var part = current with { B = current.A + fraction * (current.B - current.A) };
            if (!part.Rapid && part.B.Z < 0) foreach (var (cell, _) in changes[count - 1])
                {
                    int x = cell % NX, y = cell / NX;
                    if (Distance2((x + .5) * DX, (y + .5) * DY, part) <= radius * radius) sample[cell] = Math.Min(sample[cell], part.B.Z);
                }
            return sample;
        }
        if (count == changes.Count) return Level;
        var heights = new double[Level.Length];
        for (int i = 0; i < count; i++) foreach (var (cell, z) in changes[i]) heights[cell] = z;
        return heights;
    }
}

