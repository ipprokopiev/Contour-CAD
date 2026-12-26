record PrintPart(string Name, string Key, TriMesh Local = null, int Color = 0, double RX = 0, double RY = 0, double RZ = 0, double Percent = 100, double ShiftX = 0, double ShiftY = 0)
{
    public TriMesh Source(Design plan, Body[] bodies)
    {
        if (Local != null) return Local;
        int n = Array.IndexOf(plan.Keys, Key);
        if (n < 0 || n >= bodies.Length) throw new InvalidDataException("Липсва тяло. Изберете „Нова платформа“. / Missing body. Choose New plate.");
        return new(bodies[n].XYZ, bodies[n].Indices);
    }
    public TriMesh Rotated(TriMesh input)
    {
        var m = Matrix3D.Identity;
        m.Scale(new(Percent / 100, Percent / 100, Percent / 100));
        m.Rotate(new Quaternion(new(1, 0, 0), RX)); m.Rotate(new Quaternion(new(0, 1, 0), RY)); m.Rotate(new Quaternion(new(0, 0, 1), RZ));
        return input.Transform(m);
    }
    public PrintPart Orient(TriMesh input, double angle)
    {
        var best = this; double min = double.PositiveInfinity;
        foreach (var (x, y) in new[] { (0, 0), (90, 0), (180, 0), (270, 0), (0, 90), (0, -90) })
        {
            var candidate = this with { RX = x, RY = y, RZ = 0 };
            var mesh = candidate.Rotated(input); var p = mesh.Points(); var f = mesh.Faces;
            double low = p.Min(v => v.Z), high = p.Max(v => v.Z), baseArea = 0, unsupported = 0;
            for (int i = 0; i < f.Length; i += 3)
            {
                var a = p[f[i]]; var b = p[f[i + 1]]; var c = p[f[i + 2]];
                var n = Vector3D.CrossProduct(b - a, c - a);
                if (n.Z >= 0) continue;
                if (Math.Max(a.Z, Math.Max(b.Z, c.Z)) < low + .001) baseArea += Math.Abs(n.Z) / 2;
                else if (-n.Z > n.Length * Math.Sin(angle * Math.PI / 180) + 1e-8) unsupported += Math.Abs(n.Z) / 2;
            }
            double score = unsupported * 10 - baseArea + .01 * (high - low);
            if (score < min - 1e-7) { min = score; best = candidate; }
        }
        return best;
    }
}
record PrintJob(PrintPart[] Items, double X = 256, double Y = 256, double Z = 256, double Gap = 5, double Wall = .8, double Angle = 45)
{
    public void Validate()
    {
        if (Items == null || Items.Length > 80 || X < 10 || Y < 10 || Z < 1 || X > 5000 || Y > 5000 || Z > 5000 || Gap < 0 || Gap > 500 || Wall < 0 || Wall > 100 || Angle < 0 || Angle > 90 ||
        new[] { X, Y, Z, Gap, Wall, Angle }.Any(v => !double.IsFinite(v))) throw new InvalidDataException("Проверете платформата / Check plate");
        foreach (var p in Items)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 256 || p.Color < 0 || p.Color >= MeshIO.Colors.Length || p.Percent < .01 || p.Percent > 10000 ||
               new[] { p.RX, p.RY, p.RZ, p.ShiftX, p.ShiftY, p.Percent }.Any(v => !double.IsFinite(v) || Math.Abs(v) > 100000)) throw new InvalidDataException("Проверете модела / Check model");
            p.Local?.Validate();
        }
    }
}
record Placed(PrintPart Part, MeshCheck Check, Vector3D Delta, Rect Foot)
{
    public TriMesh World()
    {
        var m = Matrix3D.Identity; m.Translate(Delta); return Check.Mesh.Transform(m);
    }
    public MeshFile File() => new(Part.Name, World(), Part.Color);
}
class PrintPlan
{
    public readonly PrintJob Job;
    public readonly List<Placed> Parts = [];
    public readonly HashSet<int> Outside = [], Clash = [];
    public bool CanExport => Parts.Count > 0 && Outside.Count == 0 && Clash.Count == 0 && Parts.All(x => x.Check.Printable);
    public PrintPlan(PrintJob job, Design design, Body[] bodies)
    {
        job.Validate(); Job = job;
        int count = 0; double x = 0, y = 0, maxY = 0, span = 0;
        var groups = new List<(PrintPart item, MeshCheck check, double x, double y)>();
        foreach (var item in job.Items)
        {
            var input = item.Source(design, bodies); input.Validate();
            count += input.Count;
            if (count > 200000) throw new InvalidDataException("До 200 000 триъгълника / Up to 200,000 triangles");
            var check = new MeshCheck(item.Rotated(input), job.Angle, job.Wall); var b = check.Bounds;
            if (x > 0 && x + b.SizeX > job.X + .000001) { x = 0; y = maxY + job.Gap; }
            groups.Add((item, check, x, y));
            span = Math.Max(span, x + b.SizeX); maxY = Math.Max(maxY, y + b.SizeY); x += b.SizeX + job.Gap;
        }
        foreach (var g in groups)
        {
            var b = g.check.Bounds; int index = Parts.Count;
            double left = (job.X - span) / 2 + g.x + g.item.ShiftX, front = (job.Y - maxY) / 2 + g.y + g.item.ShiftY;
            var foot = new Rect(left, front, b.SizeX, b.SizeY);
            if (left < -1e-6 || front < -1e-6 || foot.Right > job.X + 1e-6 || foot.Bottom > job.Y + 1e-6 || b.SizeZ > job.Z + 1e-6) Outside.Add(index);
            for (int i = 0; i < Parts.Count; i++)
            {
                var a = Parts[i].Foot;
                if (a.Left < foot.Right + job.Gap - 1e-6 && a.Right > foot.Left - job.Gap + 1e-6 && a.Top < foot.Bottom + job.Gap - 1e-6 && a.Bottom > foot.Top - job.Gap + 1e-6) { Clash.Add(i); Clash.Add(index); }
            }
            Parts.Add(new(g.item, g.check, new(left - b.X, front - b.Y, -b.Z), foot));
        }
    }
    public byte[] Encode(string kind)
    {
        if (!CanExport) throw new InvalidDataException("Проверете моделите / Check parts");
        return MeshIO.Encode(Parts.Select(p => p.File()).ToArray(), kind);
    }
    public static object ToSolid(MeshCheck check)
    {
        if (!check.Printable || check.Shells != 1 || check.Mesh.Count > 3000) throw new InvalidDataException("Една затворена обвивка до 3000 триъгълника / One closed shell, max 3000 triangles");
        return new { op = "MeshSolid", xyz = check.Mesh.XYZ, faces = check.F, volume = check.Volume };
    }
}
partial class Studio
{
    void OpenPrint(string path = null)
    {
        if (busy) return;
        var win = new PrintWindow(this, path) { Owner = this };
        if (win.ShowDialog() != true) return;
        if (win.Converted != null) { ChangeBodies("Import", win.Converted); return; }
        past.Push(Current); future.Clear(); design = design with { Print = win.Saved }; operation = "Print"; Refresh();
    }
}

