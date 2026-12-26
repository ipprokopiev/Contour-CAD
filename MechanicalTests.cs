static partial class Tests
{
    static void MechanicalTests(Studio ui)
    {
        var k = ui.kernel;
        Body Solid(ShapeType type, double x, double y, double x2, double y2, double h, double z) =>
            k.Extrude(Sketch.Empty.Add(new(type, new(x, y), new(x2, y2))), 0, h, z).Single();
        Body Box(double x, double y, double x2, double y2, double h, double z) => Solid(ShapeType.Rectangle, x, y, x2, y2, h, z);
        Body Pin(double x, double y, double r, double h, double z) => Solid(ShapeType.Circle, x, y, x + r, y, h, z);
        Body Cut(Body a, Body b) => k.Combine("Cut", a, b).Single();
        var plate = Cut(Box(-42, -30, 42, 30, 7, 0), Pin(0, 0, 6.1, 10, -1));
        foreach (int x in new[] { -33, 33 }) foreach (int y in new[] { -21, 21 }) plate = Cut(plate, Pin(x, y, 3.2, 12, -2));
        var bolt = k.Combine("Join", Pin(0, 0, 3, 7, 0), Pin(0, 0, 5, 4, 7)).Single();
        var arm = k.Combine("Join", Box(0, -10, 58, 10, 7, 8), Pin(0, 0, 10, 7, 8)).Single();
        arm = k.Combine("Join", arm, Pin(58, 0, 10, 7, 8)).Single();
        arm = Cut(Cut(arm, Pin(0, 0, 6.1, 10, 7)), Pin(58, 0, 5, 10, 7));
        Body[] bodies = [plate, arm, Pin(0, 0, 6, 22, 0), bolt];
        Occurrence[] parts = [new("0.0","Основа"),new("0.1","Лост",0,2,Z:4,Value:35),new("0.2","Ос",0,1),
            ..(from x in new[]{-33,33} from y in new[]{-21,21} select new Occurrence("0.3","Болт",0,1,X:x,Y:y))];
        var design = Design.From(bodies, []) with { Parts = parts };
        var keys = design.Keys;
        void Example(string name, Body[] solids, Design plan)
        {
            Project.Save(name + ".contour9", [new(Sketch.Empty, solids, "Assembly", 0, plan)]);
            var frames = Project.Read(name + ".contour9", k);
            Check(frames[0].Plan.Parts.SequenceEqual(plan.Parts));
            ui.LoadFrames(frames, name + ".contour9");
        }
        Check(AssemblyModel.Bom(parts).Length == 4 && (int)AssemblyModel.Bom(parts)[3][1] == 4);
        var end = AssemblyModel.Matrices(AssemblyModel.Sample(parts, 1, 10), keys)[1].Transform(new Point3D(58, 0, 8));
        Check((end - new Point3D(0, 58, 12)).Length < 1e-8);
        Reject(() => AssemblyModel.Matrices([parts[0], parts[1] with { Value = 91 }], keys));
        Reject(() => AssemblyModel.Matrices([parts[0] with { Joint = 1, Parent = 1 }, parts[1]], keys));
        Reject(() => AssemblyModel.Matrices([parts[0] with { Joint = 2, Driver = 1 }, parts[1] with { Driver = 0 }], keys));
        var mate = AssemblyModel.Mate(parts[1], 0, new Point3D(1, 2, 3), new Point3D(10, 20, 30));
        var match = AssemblyModel.Matrices([parts[0] with { X = 5 }, mate], keys)[1].Transform(new Point3D(1, 2, 3));
        Check(match == new Point3D(15, 20, 30));
        var gear = AssemblyModel.Matrices([parts[0] with { Joint = 2, Value = 30 }, parts[1] with { Value = 0, Parent = -1, Driver = 0, Ratio = -2, Low = -90 }], keys);
        Check(Math.Abs(gear[1].M11 - .5) < 1e-7);
        foreach (int joint in new[] { 3, 4, 5, 6 }) Check(!AssemblyModel.Matrices([parts[0], parts[1] with { Joint = joint, U = 3, V = 4 }], keys)[1].IsIdentity);
        ui.dark = ui.en = false;
        Example("Hinge", bodies, design); Render(ui, "design.png");
        var checkHinge = k.Run(new { op = "Interference", data = bodies.Select(b => b.Data), clearance = .11, frames = new[] { AssemblyModel.Poses(parts, keys) } });
        Check(checkHinge.Hits.All(x => x.Volume == 0));
        var dlg = new AssemblyWindow(ui); Render(dlg, "hinge.png");
        var drawing = new DrawingWindow(ui, "Шарнир", parts);
        var result = k.Run(drawing.Request());
        var settings = drawing.Settings with { Portrait = true, First = true, Paper = 1 };
        var portrait = new DrawingWindow(ui, "", parts, 0, settings);
        Check(portrait.Settings == settings);
        File.WriteAllBytes("Portrait.pdf", Convert.FromBase64String(k.Run(portrait.Request()).Pdf));
        Example("Hinge", bodies, design with { AssemblySheet = drawing.Settings });
        Check(ui.design.AssemblySheet == drawing.Settings);
        File.WriteAllBytes("Hinge.pdf", Convert.FromBase64String(result.Pdf));
        File.WriteAllBytes("Hinge.dxf", Convert.FromBase64String(result.Dxf));
        drawing.Preview(result); Render(drawing, "sheet.png");
        var step = k.Run(new { op = "STEP", data = bodies.Select(b => b.Data), poses = AssemblyModel.Poses(parts, keys) });
        File.WriteAllBytes("Hinge.step", Convert.FromBase64String(step.File));
        var back = k.Import("Hinge.step"); Check(back.Length == 7);
        Check(Math.Abs(back.Max(b => b.Bounds[4]) - (58 * Math.Sin(35 * Math.PI / 180) + 10)) < .2);
        foreach (int d in new[] { 30, 32 })
        {
            var ring = Cut(Pin(0, 0, 40, 12, 0), Pin(0, 0, d / 2, 18, -2));
            var r = k.Run(new { op = "Drawing", data = new[] { ring.Data }, en = false, paper = "A3", hidden = true, section = true, dimensions = true, scale = 1, title = "Фланец Ø" + d, note = "Проверка на разрез", number = "Ф-01", revision = "B", date = "2026-12-26" });
            Check(r.Scale == "1:1");
            var dxf = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(r.Dxf));
            Check(dxf.Contains("HATCH") && dxf.Contains("CIRCLE") && dxf.Contains("\\U+00D8" + d) && dxf.EndsWith("EOF\r\n"));
            File.WriteAllBytes("Ring" + d + ".pdf", Convert.FromBase64String(r.Pdf));
            File.WriteAllBytes("Ring" + d + ".dxf", Convert.FromBase64String(r.Dxf));
        }
        Body[] sample = [Box(20, -12, 30, 12, 12, 0), Box(0, -10, 10, 10, 10, 0)];
        Occurrence[] pair = [new("0.0", "Stop"), new("0.1", "Slide", 0, 3, 0, High: 40)];
        var plan = Design.From(sample, []) with { Parts = pair };
        ui.dark = ui.en = true; Example("Press", sample, plan);
        Clash[] Inspect(params double[] values) => k.Run(new
        {
            op = "Interference",
            data = sample.Select(b => b.Data),
            clearance = .25,
            frames = values.Select(x => AssemblyModel.Poses([pair[0], pair[1] with { Value = x }], plan.Keys))
        }).Hits;
        Check(Inspect(0).Length == 0);
        Check(Math.Abs(Inspect(9.8).Single().Gap - .2) < 1e-6);
        Check(Inspect(10).Single().Volume == 0 && Inspect(10).Single().Gap < 1e-6);
        var hits = Inspect(Enumerable.Range(0, 11).Select(i => 4.0 * i).ToArray());
        Check(hits.Single().Step == 5 && Math.Abs(hits[0].Volume - 2000) < .0001);
        var press = new AssemblyWindow(ui); press.ShowHits(hits, true); Render(press, "press.png");
        var sheet = new DrawingWindow(ui, "Slider", pair); sheet.Preview(k.Run(sheet.Request())); Render(sheet, "english.png");
    }
}






