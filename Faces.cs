record FaceInfo(int Start, int End, string Kind, double[] Normal, double Radius, bool Internal);
record Support(Point3D Origin, Vector3D U, Vector3D V, Point[] Border, string Owner = null, int Face = -1, string Topology = null)
{
    public static Support From(Body body, int index)
    {
        var face = body.Faces[index];
        if (face.Kind != "plane") throw new InvalidDataException("face");
        var n = new Vector3D(face.Normal[0], face.Normal[1], face.Normal[2]); n.Normalize();
        var axis = Math.Abs(n.X) < .95 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
        var u = axis - Vector3D.DotProduct(axis, n) * n; u.Normalize(); var v = Vector3D.CrossProduct(n, u);
        Point3D At(int i) => new(body.XYZ[i * 3], body.XYZ[i * 3 + 1], body.XYZ[i * 3 + 2]);
        var origin = At(face.Start);
        Point Local(int i) => new(Vector3D.DotProduct(At(i) - origin, u), Vector3D.DotProduct(At(i) - origin, v));
        Rect range = Rect.Empty;
        for (int i = face.Start; i < face.End; i++) range.Union(Local(i));
        origin += u * (range.X + range.Width / 2) + v * (range.Y + range.Height / 2);
        HashSet<(int, int)> border = new();
        void Add(int a, int b)
        {
            var pair = (Math.Min(a, b), Math.Max(a, b)); if (!border.Add(pair)) border.Remove(pair);
        }
        var ix = body.Indices;
        for (int j = 0; j < ix.Length; j += 3)
        {
            var a = ix[j]; if (a < face.Start || a >= face.End) continue;
            var b = ix[j + 1]; var c = ix[j + 2]; Add(a, b); Add(b, c); Add(c, a);
        }
        return new(origin, u, v, border.SelectMany(e => new[] { Local(e.Item1), Local(e.Item2) }).ToArray());
    }
}
partial class Studio
{
    internal int picked = -1;
    FaceInfo Picked => active >= 0 && picked >= 0 && active < bodies.Length && picked < bodies[active].Faces.Length ? bodies[active].Faces[picked] : null;
    string FaceTitle() => Picked == null ? L("Щракнете върху стена", "Click a face") : Picked.Kind switch
    {
        "plane" => L("Равнинна стена", "Planar face") + "  " + (picked + 1),
        "cylinder" => (Picked.Internal ? L("Вътрешна", "Internal") : L("Външна", "External")) + $"   Ø {Picked.Radius * 2:0.###}",
        _ => L("Крива повърхнина", "Curved surface")
    };
    internal void FaceSketch()
    {
        if (Picked?.Kind != "plane") { Command("FaceSketch"); return; }
        var support = Support.From(bodies[active], picked) with { Owner = design.Keys[active], Face = picked, Topology = Signature(bodies[active]) };
        past.Push(Current); future.Clear(); operation = "FaceSketch";
        doc = Sketch.Empty with { Base = support }; selected = -1; ShowSketch(); board.Fit();
        board.Dispatcher.BeginInvoke(new Action(board.Fit), System.Windows.Threading.DispatcherPriority.Loaded);
    }
    void Highlight(Model3DGroup group, int i)
    {
        var f = Picked; var original = meshes[i];
        var body = bodies[i];
        var selectedMesh = DisplayGeometry.Face(body, f, original.Positions);
        int start = DisplayGeometry.FirstTriangle(body.Indices, f.Start), end = DisplayGeometry.FirstTriangle(body.Indices, f.End);
        var data = new int[body.Indices.Length - (end - start)];
        Array.Copy(body.Indices, data, start);
        Array.Copy(body.Indices, end, data, start, body.Indices.Length - end);
        var remaining = new MeshGeometry3D { Positions = original.Positions, TriangleIndices = new Int32Collection(data) };
        remaining.Freeze();
        var baseObject = (GeometryModel3D)group.Children.Last(); baseObject.Geometry = remaining;
        var highlight = new GeometryModel3D(selectedMesh, new DiffuseMaterial(B("#42B4EF")));
        group.Children.Add(highlight); picks[highlight] = i;
    }
}
