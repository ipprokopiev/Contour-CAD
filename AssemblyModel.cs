record Occurrence(string Key, string Name, int Parent = -1, int Joint = 0, int Axis = 2,
    double X = 0, double Y = 0, double Z = 0, double CX = 0, double CY = 0, double CZ = 0,
    double Low = 0, double High = 90, double Value = 0, double U = 0, double V = 0,
    int Driver = -1, double Ratio = 1);
record Pose(int index, double[] matrix);

static class AssemblyModel
{
    // Joints: fixed, rigid, revolute, slider, cylindrical, planar, ball.
    public static Occurrence[] Reconcile(Occurrence[] parts, List<string> keys, Feature[] steps)
    {
        if (parts.Length == 0) return parts;
        var result = parts.ToArray();
        for (int i = 0; i < result.Length; i++)
        {
            string key = result[i].Key;
            if (keys.Contains(key)) continue;
            for (int j = 0; j < steps.Length; j++)
            {
                var step = steps[j];
                if (step.Suppressed || !step.Remove.Contains(key)) continue;
                if (step.Op == "Remove" || step.Remove[0] != key) break;
                key = j + ".0";
            }
            if (!keys.Contains(key)) throw new InvalidDataException("Премахнете компонента от сглобката / Remove the component from the assembly");
            result[i] = result[i] with { Key = key };
        }
        return result;
    }
    public static Matrix3D[] Matrices(Occurrence[] parts, string[] keys, double spread = 0)
    {
        int n = parts.Length;
        if (n > 200) throw new InvalidDataException("limit");
        int[] seen = new int[n], driven = new int[n];
        double[] values = new double[n];
        var result = new Matrix3D[n];
        foreach (var p in parts)
        {
            if (p == null || !keys.Contains(p.Key) || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 80 ||
              p.Parent < -1 || p.Parent >= n || p.Driver < -1 || p.Driver >= n || p.Joint < 0 || p.Joint > 6 || p.Axis < 0 || p.Axis > 2 ||
              p.Low >= p.High || new[] { p.Low, p.High, p.Value, p.U, p.V, p.X, p.Y, p.Z, p.CX, p.CY, p.CZ, p.Ratio }.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e6))
                throw new InvalidDataException("Проверете компонента и границите / Check component and limits");
            if (p.Driver >= 0 && (p.Joint < 2 || parts[p.Driver]?.Joint < 2)) throw new InvalidDataException("Изберете подвижна връзка / Choose a movable joint");
        }
        double Drive(int i)
        {
            if (driven[i] == 1) throw new InvalidDataException("Циклична предавка / Circular drive");
            if (driven[i] == 2) return values[i];
            driven[i] = 1; var p = parts[i];
            double v = p.Value + (p.Driver < 0 ? 0 : p.Ratio * Drive(p.Driver));
            if (p.Joint >= 2 && (v < p.Low - 1e-8 || v > p.High + 1e-8)) throw new InvalidDataException($"#{i + 1} Извън границите / Outside limits");
            driven[i] = 2; return values[i] = v;
        }
        Matrix3D Solve(int i)
        {
            if (seen[i] == 1) throw new InvalidDataException("Циклична връзка / Circular joint");
            if (seen[i] == 2) return result[i];
            seen[i] = 1; var p = parts[i]; double v = Drive(i);
            Vector3D[] axes = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];
            var axis = axes[p.Axis]; var a = axes[(p.Axis + 1) % 3]; var b = axes[(p.Axis + 2) % 3];
            var pivot = new Point3D(p.CX, p.CY, p.CZ);
            var m = Matrix3D.Identity;
            if (p.Joint is 2 or 4 or 6) m.RotateAt(new Quaternion(axis, v), pivot);
            if (p.Joint == 6) { m.RotateAt(new Quaternion(a, p.U), pivot); m.RotateAt(new Quaternion(b, p.V), pivot); }
            if (p.Joint == 3) m.Translate(axis * v);
            if (p.Joint == 4) m.Translate(axis * p.U);
            if (p.Joint == 5) m.Translate(a * v + b * p.U);
            m.Translate(new(p.X, p.Y, p.Z));
            if (p.Joint != 0 && p.Parent >= 0) m.Append(Solve(p.Parent));
            seen[i] = 2; return result[i] = m;
        }
        for (int i = 0; i < n; i++) Solve(i);
        if (spread != 0) for (int i = 0; i < n; i++) result[i].Translate(new(0, 0, i * spread));
        return result;
    }
    public static Pose[] Poses(Occurrence[] parts, string[] keys, double spread = 0) => Matrices(parts, keys, spread).Select((m, i) => new Pose(Array.IndexOf(keys, parts[i].Key),
        [m.M11, m.M21, m.M31, m.OffsetX, m.M12, m.M22, m.M32, m.OffsetY, m.M13, m.M23, m.M33, m.OffsetZ])).ToArray();
    public static Occurrence Mate(Occurrence original, int target, Point3D anchor, Point3D destination)
    {
        var delta = destination - anchor;
        return original with { Parent = target, Joint = 1, Driver = -1, X = delta.X, Y = delta.Y, Z = delta.Z, CX = anchor.X, CY = anchor.Y, CZ = anchor.Z, Value = 0, Low = 0, High = 90, U = 0, V = 0 };
    }
    public static object[][] Bom(Occurrence[] parts) => parts.GroupBy(p => p.Key).Select(g => new object[] { g.First().Name, g.Count() }).ToArray();
    public static Occurrence[] Sample(Occurrence[] parts, int i, int step)
    {
        var copy = parts.ToArray();
        var p = copy[i]; copy[i] = p with { Value = p.Low + (p.High - p.Low) * step / 10 };
        return copy;
    }
}
partial class Studio
{
    void OpenAssembly()
    {
        if (bodies.Length == 0 || busy) return;
        var dlg = new AssemblyWindow(this) { Owner = this };
        if (dlg.ShowDialog() != true || (design.Parts.SequenceEqual(dlg.Parts) && design.AssemblySheet == dlg.Sheet)) return;
        past.Push(Current); future.Clear();
        design = design with { Parts = dlg.Parts, AssemblySheet = dlg.Sheet }; operation = "Assembly"; Refresh();
    }
    void OpenDrawing()
    {
        if (bodies.Length == 0 || busy) return;
        var dlg = new DrawingWindow(this, Path.GetFileNameWithoutExtension(name), saved: design.Sheet) { Owner = this };
        if (dlg.ShowDialog() != true || design.Sheet == dlg.Settings) return;
        past.Push(Current); future.Clear(); design = design with { Sheet = dlg.Settings }; operation = "Drawing"; Refresh();
    }
}


