using System.Windows.Media.Imaging;
static partial class Tests
{
    static int checks;
    static void Check(bool value)
    {
        checks++; if (!value) throw new Exception("Check " + checks);
    }
    static void Reject(Action a)
    {
        try { a(); } catch (InvalidDataException) { Check(true); return; }
        throw new Exception("Accepted");
    }
    static void Render(Window window, string path, int width = 1200, int height = 740)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var f = File.Create(path); png.Save(f);
    }
    public static int Run()
    {
        try
        {
            var folder = Path.Combine(Directory.GetCurrentDirectory(), "ContourTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Directory.SetCurrentDirectory(folder);
            if (Environment.GetCommandLineArgs().Contains("--viewport-ui"))
            {
                var app = new Studio { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
                try
                {
                    app.Show(); app.VerifyViewport(Check);
                    PumpUntil(() => app.IsLoaded);
                    app.UpdateLayout();
                    var width = app.ViewWidth;
                    for (int i = 0; i < 5; i++) app.Wheel(120);
                    Check(app.EdgesMoving);
                    PumpUntil(() => !app.EdgesMoving);
                    Check(Math.Abs(app.ViewWidth / width - Math.Pow(.86, 5)) < 1e-6);
                    for (int i = 0; i < 5; i++) app.Wheel(-120);
                    PumpUntil(() => !app.EdgesMoving);
                    Check(Math.Abs(app.ViewWidth / width - 1) < 1e-6);
                }
                finally { app.Close(); }
                File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--viewport"))
            {
                var app = new Studio();
                try { app.VerifyViewport(Check); Render(app, "viewport.png"); }
                finally { app.kernel.Dispose(); }
                File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--bench-view")) { new Studio().BenchmarkView(); return 0; }
            if (Environment.GetCommandLineArgs().Contains("--updates") || Environment.GetCommandLineArgs().Contains("--live-update"))
            {
                UpdateTests(Environment.GetCommandLineArgs().Contains("--live-update"));
                File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--pull"))
            {
                PullTests(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--start-ui"))
            {
                ModalTests(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--start"))
            {
                StartTests(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--parameters"))
            {
                var studio = new Studio();
                ParametricTests(studio); studio.kernel.Dispose(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--mechanical"))
            {
                var studio = new Studio(); MechanicalTests(studio); studio.kernel.Dispose(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--metal"))
            {
                var studio = new Studio(); MetalTests(studio); studio.kernel.Dispose(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--cam"))
            {
                var studio = new Studio(); CamTests(studio); studio.kernel.Dispose(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            if (Environment.GetCommandLineArgs().Contains("--print"))
            {
                var studio = new Studio(); PrintTests(studio); studio.kernel.Dispose(); File.WriteAllText("report.txt", checks + " checks passed"); return 0;
            }
            var doc = Sketch.Empty;
            Point[] corners = [new(0, 0), new(60, 0), new(60, 20), new(30, 20), new(30, 50), new(0, 50)];
            for (int i = 0; i < corners.Length; i++)
            {
                doc = doc.Add(new(ShapeType.Line, corners[i], corners[(i + 1) % corners.Length], i % 2 == 0 ? Rule.Horizontal : Rule.Vertical));
                if (i < 5) Reject(() => new Solid(doc));
            }
            foreach (var p in Enum.GetValues<Plane>())
            {
                var s = new Solid(doc with { Plane = p }); Check(s.Volume == 52500); s.Export(p + ".stl");
            }
            var changed = doc.Edit(0, doc.Items[0].Adjust(new(70, 3)));
            Check(changed.Items[1].B == new Point(70, 20) && changed.Items[0].B.Y == 0);
            Check(new Solid(changed).Volume == 57500);
            Reject(() => new Solid(doc.Remove(2)));
            Reject(() => new Solid(doc.Edit(1, doc.Items[1] with { B = new(60, -20) })));
            doc.Save("Bracket.contour2");
            var read = Sketch.Read("Bracket.contour2"); Check(doc.Items.SequenceEqual(read.Items));
            File.WriteAllText("legacy.contour0", "{\"Round\":false,\"Width\":80,\"Depth\":50,\"Height\":25}");
            Check(new Solid(Sketch.Read("legacy.contour0")).Volume == 100000);
            File.WriteAllText("legacy.contour0", "{\"Round\":true,\"Width\":80,\"Depth\":50,\"Height\":25}");
            var cyl = new Solid(Sketch.Read("legacy.contour0"));
            Check(Math.Abs(cyl.Volume - 40000 * Math.PI) < 1e-8); cyl.Export("Cylinder.stl");
            var ui = new Studio(); Render(ui, "start.png"); Render(ui, "small.png", 960, 550);
            var b = ui.board;
            void Click(double x, double y) => b.Down(b.Screen(new Point(x, y)));
            ui.SetTool(ShapeType.Rectangle); Click(-60, -30); Click(20, 30);
            Check(ui.doc.Items.Length == 1);
            ui.SetTool(ShapeType.Circle); Click(50, 0); Click(70, 0);
            Check(ui.doc.Items.Length == 2);
            ui.History(false); Check(ui.doc.Items.Length == 1);
            ui.History(true); Check(ui.doc.Items.Length == 2);
            ui.SetTool(ShapeType.Line); Click(-60, -50); Click(20, -50);
            ui.SelectItem(0); Render(ui, "sketch.png");
            ui.ShowModel(); Render(ui, "model.png");
            ui.LoadDoc(doc); Render(ui, "bracket.png");
            ui.Dimension(0, false); ui.primary.Text = "70,5";
            ui.apply();
            Check(ui.doc.Items[0].Radius == 70.5 && ui.doc.Items[1].B.X == 70.5);
            ui.en = true; ui.LoadDoc(doc); Render(ui, "english.png");
            ui.ShowModel(); Render(ui, "angle.png");
            ui.LoadDoc(Sketch.Empty); ui.SetTool(ShapeType.Line);
            Click(0, 0); Click(40, 0); Click(40, 40); Click(0, 0);
            Check(new Solid(ui.doc).Volume == 20000);
            var square = new Entity(ShapeType.Rectangle, new(), new(8, 8), Rule.Square).Adjust(new(-20, 10));
            Check(square.B == new Point(-20, 20));
            var moved = ui.doc.Edit(0, ui.doc.Items[0].Adjust(new(60, 0)));
            Check(moved.Items[1].A == new Point(60, 0));
            Reject(() => (doc with { Height = -1 }).Check());
            Reject(() => (doc with { Version = 3 }).Check());
            var sketch = Sketch.Empty.Add(new(ShapeType.Rectangle, new(-50, -30), new(50, 30))) with { Height = 12 };
            var k = ui.kernel;
            foreach (var plane in Enum.GetValues<Plane>())
            {
                var concave = k.Extrude(doc with { Plane = plane }, 0, -25, 3).Single();
                Check(Math.Abs(concave.Volume - 52500) < .001);
                Check(concave.Indices.All(i => i >= 0 && 3 * i < concave.XYZ.Length));
            }
            Reject(() => k.Extrude(doc.Remove(2), 0, 25, 0));
            Check(Math.Abs(k.Extrude(Sketch.Read("legacy.contour0"), 0, 25, 0).Single().Volume - 40000 * Math.PI) < 1e-5);
            var plate = k.Extrude(sketch, 0, 12, 0).Single(); Check(Math.Abs(plate.Volume - 72000) < .001);
            var bossSketch = sketch.Add(new(ShapeType.Circle, new(), new(19, 0)));
            var boss = k.Extrude(bossSketch, 1, 18, 8).Single();
            Check(Math.Abs(boss.Volume - Math.PI * 361 * 18) < .001);
            var cut = k.Combine("Cut", plate, boss).Single();
            var common = k.Combine("Intersect", plate, boss).Single();
            Check(Math.Abs(common.Volume - 4 * Math.PI * 361) < .001);
            Check(Math.Abs(cut.Volume + common.Volume - plate.Volume) < .001);
            var joined = k.Combine("Join", plate, boss).Single();
            Check(Math.Abs(joined.Volume - plate.Volume - 14 * Math.PI * 361) < .001);
            var chamfer = k.Modify("Chamfer", plate, [0], 2).Single();
            Check(chamfer.Volume < plate.Volume);
            var vertical = Enumerable.Range(0, plate.Edges.Length).Where(i => Math.Abs(plate.Edges[i][2] - plate.Edges[i][5]) > 11).ToArray();
            Check(vertical.Length == 4);
            var rounded = k.Modify("Fillet", plate, vertical, 7).Single();
            Check(rounded.Volume < plate.Volume);
            ui.en = false; ui.LoadDoc(sketch);
            ui.ChangeBodies("Extrude", [plate]);
            ui.ChangeBodies("Fillet", [rounded], [0]);
            ui.Commit(bossSketch, 1);
            ui.ChangeBodies("Extrude", [boss]);
            Check(ui.bodies.Length == 2);
            k.Step("Pair.step", ui.bodies);
            Check(k.Import("Pair.step").Length == 2);
            var merged = k.Combine("Join", rounded, boss);
            ui.ChangeBodies("Join", merged, [0, 1]);
            ui.History(false); Check(ui.bodies.Length == 2); ui.History(true); Check(ui.bodies.Length == 1);
            foreach (var pos in new[] { (0, 0), (-38, -18), (-38, 18), (38, -18), (38, 18) })
            {
                var holed = k.Hole(ui.bodies[0], Plane.XY, pos.Item1, pos.Item2, pos.Item1 == 0 ? 22 : 9);
                ui.ChangeBodies("Hole", holed, [0]);
            }
            var part = ui.bodies[0];
            Check(Math.Abs(part.Volume - (merged[0].Volume - Math.PI * (121 * 26 + 4 * 4.5 * 4.5 * 12))) < .001);
            Reject(() => k.Hole(part, Plane.XY, 500, 500, 3));
            Reject(() => k.Modify("Fillet", plate, [0], 1000));
            k.Step("Mount.step", [part]); part.STL("Mount.stl");
            var reload = k.Import("Mount.step").Single(); Check(Math.Abs(reload.Volume - part.Volume) < .01);
            Project.Save("Mount.contour5", ui.Frames());
            var frames = Project.Read("Mount.contour5", k); Check(frames.Length == 11);
            Check(Math.Abs(frames.Last().Bodies.Single().Volume - part.Volume) < .0001);
            ui.LoadFrames(frames, "Mount.contour5"); Render(ui, "mount.png");
            ui.en = true; ui.dark = true; ui.LoadFrames(frames, "Mount.contour5"); Render(ui, "dark.png");
            ui.History(false); Check(ui.bodies.Length == 1);
            ui.LoadDoc(sketch); ui.ShowModel();
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            var context = System.Threading.SynchronizationContext.Current;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
            var loop = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            var deadline = DateTime.UtcNow.AddSeconds(15);
            timer.Tick += (_, _) => { if (ui.bodies.Length > 0 || DateTime.UtcNow > deadline) loop.Continue = false; };
            PumpUntil(() => ui.pull.Ready);
            ui.apply(); timer.Start(); System.Windows.Threading.Dispatcher.PushFrame(loop); timer.Stop();
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            Check(ui.model && ui.bodies.Length == 1 && Math.Abs(ui.bodies[0].Volume - 72000) < .001);
            AdvancedTests(ui);
            ParametricTests(ui);
            MechanicalTests(ui);
            MetalTests(ui);
            CamTests(ui);
            PrintTests(ui);
            PullTests();
            StartTests();
            ui.VerifyViewport(Check);
            UpdateTests(false);
            k.Dispose();
            File.WriteAllText("report.txt", checks + " checks passed"); return 0;
        }
        catch (Exception ex) { File.WriteAllText("report.txt", ex.ToString()); return 1; }
    }
}
