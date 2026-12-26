class Solid
{
    public MeshGeometry3D Mesh = new();
    public double Volume;
    const double eps = 1e-10;
    static double Cross(Point a, Point b, Point c) => Vector.CrossProduct(b - a, c - a);
    static bool Intersects(Point a, Point b, Point c, Point d)
    {
        if (!new Rect(a, b).IntersectsWith(new Rect(c, d))) return false;
        return Cross(a, b, c) * Cross(a, b, d) <= 0 && Cross(c, d, a) * Cross(c, d, b) <= 0;
    }
    public Solid(Sketch doc)
    {
        doc.Check();
        var p = doc.Outline(doc.Profile).ToList();
        if (p.Count < 3) throw new InvalidDataException();
        for (int i = p.Count - 1; i >= 0; i--)
        {
            var prev = p[(i + p.Count - 1) % p.Count]; var next = p[(i + 1) % p.Count];
            if (Math.Abs(Cross(prev, p[i], next)) <= eps)
            {
                if (Vector.Multiply(p[i] - prev, next - p[i]) <= 0) throw new InvalidDataException();
                p.RemoveAt(i);
            }
        }
        int n = p.Count;
        if (n < 3) throw new InvalidDataException();
        double twice = 0;
        for (int i = 0; i < n; i++)
        {
            int k = (i + 1) % n;
            twice += Cross(p[0], p[i], p[k]);
            for (int j = i + 2; j < n; j++)
                if ((j + 1) % n != i && Intersects(p[i], p[k], p[j], p[(j + 1) % n])) throw new InvalidDataException();
        }
        if (Math.Abs(twice) <= eps) throw new InvalidDataException();
        if (twice < 0) p.Reverse();
        var shape = doc.Items[doc.Profile];
        Volume = doc.Height * (shape.Type == ShapeType.Circle ? Math.PI * shape.Radius * shape.Radius : Math.Abs(twice) / 2);
        Point3D Low(Point q) => doc.World(q, 0);
        Point3D High(Point q) => doc.World(q, doc.Height);
        void Triangle(Point3D a, Point3D b, Point3D c)
        {
            foreach (var v in new[] { a, b, c }) { Mesh.TriangleIndices.Add(Mesh.Positions.Count); Mesh.Positions.Add(v); }
        }
        for (int i = 0; i < n; i++)
        {
            var a = p[i]; var b = p[(i + 1) % n];
            Triangle(Low(a), Low(b), High(b)); Triangle(Low(a), High(b), High(a));
        }
        // Ear clipping supports concave simple polygons.
        while (p.Count > 2)
        {
            int count = p.Count;
            for (int i = 0; i < count; i++)
            {
                var a = p[(i + count - 1) % count]; var b = p[i]; var c = p[(i + 1) % count];
                if (Cross(a, b, c) <= eps || p.Any(q => q != a && q != b && q != c && Cross(a, b, q) >= -eps &&
                        Cross(b, c, q) >= -eps && Cross(c, a, q) >= -eps)) continue;
                Triangle(Low(c), Low(b), Low(a)); Triangle(High(a), High(b), High(c));
                p.RemoveAt(i); break;
            }
            if (count == p.Count) throw new InvalidDataException();
        }
    }
    public void Export(string path)
    {
        var tmp = path + Guid.NewGuid() + ".tmp";
        using (var f = new BinaryWriter(File.Create(tmp)))
        {
            var p = Mesh.Positions;
            f.Write(new byte[80]); f.Write(p.Count / 3);
            Point3D Rounded(int i) => new((float)p[i].X, (float)p[i].Y, (float)p[i].Z);
            for (int i = 0; i < p.Count; i += 3)
            {
                var a = Rounded(i); var b = Rounded(i + 1); var c = Rounded(i + 2);
                var v = Vector3D.CrossProduct(b - a, c - a);
                if (v.Length == 0) throw new InvalidDataException();
                v.Normalize();
                foreach (var u in new[] { v, (Vector3D)a, (Vector3D)b, (Vector3D)c })
                {
                    f.Write((float)u.X); f.Write((float)u.Y); f.Write((float)u.Z);
                }
                f.Write((ushort)0);
            }
        }
        File.Move(tmp, path, true);
    }
}
