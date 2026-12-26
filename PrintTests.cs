static partial class Tests
{
    static void PrintTests(Studio ui)
    {
        var k = ui.kernel;
        Body Box(double x, double y, double dx, double dy, double h, double baseZ = 0) => k.Extrude(Sketch.Empty.Add(new(ShapeType.Rectangle, new(x, y), new(x + dx, y + dy))), 0, h, baseZ).Single();
        Body Round(double x, double y, double radius, double height, double baseZ = 0) => k.Extrude(Sketch.Empty.Add(new(ShapeType.Circle, new(x, y), new(x + radius, y))), 0, height, baseZ).Single();
        var cube = Box(0, 0, 20, 20, 20);
        var design = Design.From([cube], []);
        var cubeJob = new PrintJob([new("Cube 20", "0.0")], 180, 180, 180);
        var p = new PrintPlan(cubeJob, design, [cube]); var c = p.Parts[0].Check;
        Check(p.CanExport && c.Mesh.Count == 12 && c.V.Length == 8);
        Check(Math.Abs(c.Volume - 8000) < 1e-6 && Math.Abs(c.MinWall - 20) < 1e-6);
        Check(c.Overhang.Count == 0 && c.Thin.Count == 0);
        foreach (var kind in new[] { "3mf", "stl", "ascii", "obj" })
        {
            string path = kind == "ascii" ? "Cube20-ascii.stl" : "Cube20." + kind;
            File.WriteAllBytes(path, p.Encode(kind));
            var obj = MeshIO.Read(path).Single();
            var mesh = new MeshCheck(obj.Mesh);
            Check(mesh.Printable && mesh.Mesh.Count == 12);
            Check(mesh.Bounds.SizeX == 20 && mesh.Bounds.SizeY == 20 && mesh.Bounds.SizeZ == 20 && mesh.Bounds.Z == 0);
        }
        Check(new MeshCheck(MeshIO.Read("Cube20.stl", 25.4)[0].Mesh).Bounds.SizeX == 508);
        Check(new MeshCheck(MeshIO.Read("Cube20.3mf", 25.4)[0].Mesh).Bounds.SizeX == 20);
        foreach (string format in new[] { "3mf", "stl" })
        {
            string reviewed = Path.Combine(Environment.GetEnvironmentVariable("CONTOUR_SLICER_CHECK") ?? AppContext.BaseDirectory, "Reviewed-" + format + ".3mf");
            if (File.Exists(reviewed))
            {
                var external = new MeshCheck(MeshIO.Read(reviewed).Single().Mesh);
                Check(external.Printable && Math.Abs(external.Volume - 8000) < .0001);
                Check(new[] { external.Bounds.SizeX, external.Bounds.SizeY, external.Bounds.SizeZ }.All(s => Math.Abs(s - 20) < 1e-5));
            }
        }
        var converted = k.Run(PrintPlan.ToSolid(c)).Bodies.Single(); Check(Math.Abs(converted.Volume - 8000) < 1e-5 && converted.Faces.Length == 6);
        var missing = c.Mesh with { Faces = c.F[3..] };
        var gap = new MeshCheck(missing); Check(!gap.Printable && gap.Open.Count == 3);
        Check(new MeshCheck(gap.Repair()).Printable);
        var swapped = c.F.ToArray(); (swapped[0], swapped[1]) = (swapped[1], swapped[0]);
        var bad = new MeshCheck(c.Mesh with { Faces = swapped });
        Check(bad.Reversed == 1 && !bad.Printable);
        Check(new MeshCheck(bad.Repair()).Printable);
        var repeats = new MeshCheck(c.Mesh with { Faces = [.. c.F, .. c.F[..3], 0, 0, 0] });
        Check(repeats.Duplicate == 1 && repeats.Degenerate == 1 && !repeats.Printable);
        Check(new MeshCheck(repeats.Repair()).Printable);
        var overlap = new MeshCheck(TriMesh.From([new(0, 0, 0), new(10, 0, 0), new(0, 10, 0), new(1, 1, -1), new(1, 1, 1), new(9, 8, 2)], [0, 1, 2, 3, 4, 5]));
        Check(overlap.Intersections == 1);
        var thin = Box(0, 0, 40, 40, .5);
        var warning = new MeshCheck(new(thin.XYZ, thin.Indices)); Check(warning.Thin.Count > 0 && Math.Abs(warning.MinWall - .5) < 1e-6);
        var tipped = cubeJob with { Items = [cubeJob.Items[0] with { RX = 45, Percent = 150 }] };
        var turn = new PrintPlan(tipped, design, [cube]); Check(turn.Parts[0].Check.Overhang.Count == 0 && turn.Parts[0].Check.Bounds.SizeZ > 42);
        var oversized = new PrintPlan(cubeJob with { X = 15 }, design, [cube]); Check(!oversized.CanExport && oversized.Outside.Count == 1);
        Reject(() => oversized.Encode("3mf"));
        var conflict = new PrintPlan(cubeJob with { Items = [cubeJob.Items[0], cubeJob.Items[0] with { ShiftX = -10 }] }, design, [cube]); Check(!conflict.CanExport && conflict.Clash.Count == 2);
        File.WriteAllBytes("OpenCube.stl", MeshIO.Encode([new("Open", missing)], "stl"));
        File.WriteAllText("tri.obj", "v 0 0 0\nv 5 0 0\nv 0 5 0\nf -3 -2 -1\n");
        Check(MeshIO.Read("tri.obj")[0].Mesh.Count == 1);
        File.WriteAllText("bad.stl", "solid invalid\nendsolid"); Reject(() => MeshIO.Read("bad.stl"));
        File.WriteAllText("bad.obj", "v 0 0 0\nf 1 2 3"); Reject(() => MeshIO.Read("bad.obj"));
        void Example(string name, Body[] parts, PrintJob job, bool dark)
        {
            var d = Design.From(parts, []) with { Print = job };
            var file = name + ".contour9"; Project.Save(file, [new(Sketch.Empty, parts, "Print", 0, d)]);
            var reload = Project.Read(file, k); ui.dark = ui.en = dark; ui.LoadFrames(reload, file);
            var view = new PrintWindow(ui);
            var placed = new PrintPlan(ui.design.Print, ui.design, ui.bodies);
            File.AppendAllLines("checks.txt", placed.Parts.Select(t => $"{name} {t.Part.Name} {t.Check.Mesh.Count} triangles open={t.Check.Open.Count} reversals={t.Check.Reversed} bad={t.Check.NonManifold} duplicates={t.Check.Duplicate} crossings={t.Check.Intersections}"));
            Check(placed.CanExport);
            view.Display(placed, 0); Check(view.Read().Items.Length == parts.Length);
            Render(view, name + ".png"); Render(ui, name + "-model.png");
            File.WriteAllBytes(name + ".3mf", placed.Encode("3mf")); var reimport = MeshIO.Read(name + ".3mf");
            Check(reimport.Length == parts.Length && reimport.Last().Color == job.Items.Last().Color);
            Check(reimport.All(x => new MeshCheck(x.Mesh).Printable));
        }
        Example("Cube20", [cube], cubeJob, true);
        var basePlate = Box(0, 0, 84, 54, 6);
        foreach (double x in new[] { 10d, 74d }) foreach (double y in new[] { 10d, 44d }) basePlate = k.Combine("Cut", basePlate, Round(x, y, 3.5, 10, -1)).Single();
        basePlate = k.Combine("Join", basePlate, Round(42, 27, 19, 13, 5)).Single();
        basePlate = k.Combine("Cut", basePlate, Round(42, 27, 12, 22, -1)).Single();
        var bush = k.Combine("Cut", Round(0, 0, 12, 28), Round(0, 0, 5, 30, -1)).Single();
        var clip = k.Combine("Join", Box(0, 0, 40, 34, 5), Box(0, 0, 40, 5, 38)).Single();
        clip = k.Combine("Cut", clip, Round(20, 21, 6, 9, -1)).Single();
        Example("PrintKit", [basePlate, bush, clip], new([new("Основа", "0.0"), new("Втулка", "0.1", Color: 1), new("Планка", "0.2", Color: 2)], 180, 180, 180, 7), false);
        var cylinder = new MeshCheck(new TriMesh(bush.XYZ, bush.Indices));
        var reduced = new MeshCheck(cylinder.Reduce(1));
        Check(reduced.Mesh.Count < cylinder.Mesh.Count && reduced.Printable);
        var tilted = tipped with { Angle = 30 };
        Check(new PrintPlan(tilted, design, [cube]).Parts[0].Check.Unsupported > 0);
        var flat = tilted.Items[0].Orient(c.Mesh, tilted.Angle);
        Check(new PrintPlan(tilted with { Items = [flat] }, design, [cube]).Parts[0].Check.Unsupported == 0);
        var free = new PrintJob([new("Mesh", "", c.Mesh, ShiftX: 3)]);
        Project.Save("MeshOnly.contour9", [new(Sketch.Empty, [], "Print", -1, Design.Empty with { Print = free })]);
        var read = Project.Read("MeshOnly.contour9", k)[0].Plan;
        var restored = new PrintPlan(read.Print, read, []);
        Check(restored.CanExport && restored.Parts[0].Foot.X == 121);
        File.WriteAllBytes("broken.3mf", [0, 1, 2, 3]); Reject(() => MeshIO.Read("broken.3mf"));
        var previous = Project.Read(Path.Combine(AppContext.BaseDirectory, "Examples", "MillPlate.contour8"), k);
        Check(previous[0].Plan.Cam != null && previous[0].Plan.Print == null);
    }
}



