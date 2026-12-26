static partial class Tests
{
    static void MetalTests(Studio ui)
    {
        var k = ui.kernel;
        ui.dark = ui.en = false;
        Result Build(MetalSpec spec, bool frame = false) => k.Run(new { op = frame ? "FrameMetal" : "SheetMetal", spec, preview = true });
        var part = new MetalSpec();
        var sheet = Build(part);
        Check(Math.Abs(sheet.Bends[0][4] - 4.398) < .001);
        Check(Math.Abs(sheet.Length - (170 + 2 * Math.PI * 1.4)) < 1e-6);
        Check(sheet.Bodies.Length == 1 && Math.Abs(sheet.Flat.Bounds[3] - sheet.Length) < 1e-5);
        Check(sheet.Outline.Length == 20);
        var holes = part.Holes.Sum(h => Math.PI * h[2] * h[2] / 4);
        Check(Math.Abs(sheet.Flat.Volume - 2 * (sheet.Length * 100 - holes - 4 * 3 * (2 + Math.PI * 1.4))) < 1e-4);
        var table = Build(part with { Table = [[90, 5]] }); Check(table.Length == 180);
        Check(Math.Abs(table.Bodies.Single().Bounds[5] - sheet.Bodies.Single().Bounds[5]) < 1e-4);
        var plain = Build(MetalSpec.Blank); Check(plain.Bends.Length == 0 && Math.Abs(plain.Flat.Volume - 18000) < .001);
        Check(Build(MetalSpec.Hem).Bends[0][3] == 180);
        Reject(() => Build(part with { K = 1.1 }));
        Reject(() => Build(part with { Holes = [[10, 20, 6], [12, 21, 6]] }));
        Reject(() => Build(part with { Holes = [[36, 20, 8]] }));
        Reject(() => Build(part with { Runs = [35, 1, 35] }));
        Reject(() => Build(part with { Holes = [], Runs = [50, 50, 50, 50, 20], Angles = [90, 90, 90, 90] }));
        Reject(() => Build(part with { Table = [[90, 4], [90, 5]] }));
        var skid = Build(part, true);
        Check(skid.Bodies.Length == 18 && skid.Cuts.Length == 14);
        Check(Math.Abs(skid.Bodies[0].Volume - 291840) < .001);
        Check(Math.Abs(skid.Bodies.Last().Volume - 320) < .001);
        Check(skid.Free.SequenceEqual(new double[] { 99, 1859 }));
        Check(skid.Cuts.Sum(c => c.Length + c.Loss) + skid.Free.Sum() == 12000);
        var regular = Build(part with { Mitre = false, Height = 0, Shelf = 0, Cross = 0 }, true);
        Check(regular.Cuts[1].Length == 520 && regular.Cuts[0].Angle == 90 && regular.Bodies.Length == 4);
        var custom = Build(part with { Axes = [[0, 0, 0, 300, 400, 0], [0, 0, 0, 0, 0, 500]] }, true);
        Check(custom.Cuts[0].Length == 500 && Math.Abs(custom.Bodies[0].Volume - 152000) < .0001);
        var rhs = Build(part with { Profile = 1, Depth = 60, Axes = [[0, 0, 0, 300, 400, 0]] }, true);
        Check(Math.Abs(rhs.Bodies[0].Volume - 500 * (40 * 60 - 36 * 56)) < .001);
        var tube = Build(part with { Profile = 2, Axes = [[0, 0, 0, 300, 400, 0]] }, true);
        Check(Math.Abs(tube.Bodies[0].Volume - 500 * Math.PI * (400 - 324)) < .001);
        Check(MetalWindow.PatternPoint(new(140, 126), 100, 250, 2) == new Point(20, 62));
        Reject(() => Build(part with { Stock = 600 }, true));
        Reject(() => Build(part with { T = 22 }, true));
        Reject(() => Build(part with { Shelf = 750 }, true));
        Reject(() => Build(part with { Cross = 30 }, true));
        var s = MetalSpec.Bracket; var z = Build(s);
        Check(z.Bends[1][3] == -90);
        void Example(string name, MetalSpec spec, Result preview, bool frame)
        {
            var feature = spec.Make(frame);
            var built = ui.Build(Design.Empty with { Steps = [feature] }, Sketch.Empty);
            Check(built.Bodies.Length == preview.Bodies.Length);
            var path = name + ".contour9";
            Project.Save(path, [new(Sketch.Empty, built.Bodies, feature.Op, 0, built.Design)]);
            var frames = Project.Read(path, k); ui.LoadFrames(frames, path);
            Check(ui.design.Steps[0].Metal.Runs.SequenceEqual(spec.Runs));
            var dlg = new MetalWindow(ui, frame, 0); var m = dlg.ReadSpec();
            Check(m.Holes.Length == spec.Holes.Length && m.Angles.SequenceEqual(spec.Angles) && m.Cross == spec.Cross);
            dlg.ShowResult(preview, false); Render(dlg, name + ".png");
            File.WriteAllBytes(name + ".csv", dlg.Csv());
            if (!frame)
            {
                File.WriteAllBytes(name + ".dxf", Convert.FromBase64String(preview.Dxf));
                dlg.ShowResult(preview, true); Render(dlg, name + "-flat.png");
                var step = name + "-flat.step"; k.Step(step, [preview.Flat]);
                Check(Math.Abs(k.Import(step)[0].Volume - preview.Flat.Volume) < .001);
            }
            k.Step(name + ".step", preview.Bodies);
            Check(k.Import(name + ".step").Length == preview.Bodies.Length);
            Render(ui, name + "-design.png");
        }
        Example("Channel", part, sheet, false);
        Example("BracketZ", s, z, false);
        ui.en = ui.dark = true; Example("Bench", part, skid, true);
        ui.en = ui.dark = false;
        var bg = new MetalWindow(ui, true, 0); bg.ShowResult(skid, false); Render(bg, "Bench-bg.png"); File.WriteAllBytes("Bench.csv", bg.Csv());
        var changed = ui.Build(ui.design with { Steps = [(part with { X = 1200 }).Make(true)] }, Sketch.Empty);
        Check(Math.Abs(changed.Bodies[0].Bounds[3] - 1200) < 1e-4);
        var original = ui.Frames()[^1];
        var updated = new Frame(Sketch.Empty, changed.Bodies, "FrameMetal", 0, changed.Design);
        Project.Save("History.contour9", [original, updated]);
        ui.LoadFrames(Project.Read("History.contour9", k), "History.contour9");
        ui.History(false); Check(ui.design.Steps[0].Metal.X == 1000);
        ui.History(true); Check(ui.design.Steps[0].Metal.X == 1200);
        var defaultSheet = new MetalWindow(ui, false);
        Check(defaultSheet.ReadSpec().Holes.Length == 0);
        Check(Build(defaultSheet.ReadSpec()).Bends.Length == 2);
        var old = Project.Read(Path.Combine(AppContext.BaseDirectory, "Examples", "Hinge.contour6"), k);
        Check(old[0].Plan.Parts.Length == 7);
    }
}




