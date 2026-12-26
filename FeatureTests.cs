using System.Windows.Threading;
static partial class Tests
{
    static void AdvancedTests(Studio ui)
    {
        var k = ui.kernel;
        string oldFile = Path.Combine(AppContext.BaseDirectory, "..", "Contour-0.3", "Mount.contour3");
        if (File.Exists(oldFile))
        {
            var legacy = Project.Read(oldFile, k);
            Check(legacy.Last().Bodies.Length == 1 && legacy.Last().Bodies[0].Faces.Length > 0);
        }
        string v4 = Path.Combine(AppContext.BaseDirectory, "Examples", "Mount.contour4");
        if (File.Exists(v4)) { var prev4 = Project.Read(v4, k); Check(prev4.Last().Bodies.Length == 1); }
        ui.testing = true; ui.en = false; ui.dark = false;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        void Invoke(string op)
        {
            ui.Command(op);
            if(ui.pull!=null) PumpUntil(()=>ui.pull.Ready);
            ui.apply();
            var loop = new DispatcherFrame(); var deadline = DateTime.UtcNow.AddSeconds(70);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { if (!ui.Busy || DateTime.UtcNow > deadline) loop.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(loop); timer.Stop();
            if (ui.testFailure != null) throw new Exception(op, ui.testFailure);
            Check(!ui.Busy && ui.model && ui.Frames().Last().Op == op);
        }
        Body Current() => ui.bodies[ui.active];
        void Save(string file)
        {
            Project.Save(file + ".contour5", ui.Frames());
            var reload = Project.Read(file + ".contour5", k);
            Check(reload.Length == ui.Frames().Length);
            Check(Math.Abs(reload.Last().Bodies.Last().Volume - ui.bodies.Last().Volume) < 1e-4);
            ui.LoadFrames(reload, file + ".contour5");
        }
        var box = Sketch.Empty.Add(new(ShapeType.Rectangle, new(-20, -15), new(20, 15))) with { Height = 20 };
        ui.LoadDoc(box); Invoke("Extrude");
        Render(ui, "box.png");
        Check(ui.TestPick());
        ui.picked = Array.FindIndex(Current().Faces, f => f.Kind == "plane" && f.Normal[2] > .99);
        Invoke("Shell"); Check(Math.Abs(Current().Volume - 7152) < .01); Save("Shell");
        ui.History(false);
        ui.picked = Array.FindIndex(Current().Faces, f => f.Kind == "plane" && f.Normal[0] > .99);
        ui.FaceSketch();
        Check(ui.doc.Base.Border.Length == 8);
        var probe = ui.doc.Add(new(ShapeType.Circle, new(), new(4, 0))) with { Height = 8 };
        ui.Commit(probe, 0); Render(ui, "face.png"); Invoke("Extrude");
        Check(Math.Abs(Current().Mesh().Bounds.X - 20) < 1e-6 && Math.Abs(Current().Mesh().Bounds.SizeX - 8) < 1e-6);
        Save("SideBoss"); Check(ui.doc.Base != null);
        var before = ui.design;
        var wider = before with { Steps = before.Steps.Select((f, i) => i == 0 ? f with { Sketch = f.Sketch.Edit(0, f.Sketch.Items[0] with { B = new(30, 15) }) } : f).ToArray() };
        var rebound = ui.Build(wider, ui.doc);
        Check(Math.Abs(rebound.Bodies[1].Bounds[0] - 30) < 1e-5);
        var ring = Sketch.Empty.Add(new(ShapeType.Circle, new(20, 0), new(25, 0)));
        ui.LoadDoc(ring); Invoke("Revolve"); Check(Math.Abs(Current().Volume - 40 * Math.PI * Math.PI * 25) < .001);
        ui.LoadDoc(ring); Invoke("Sweep"); Check(Current().Volume > 4100); Save("Sweep");
        ui.LoadDoc(box.Add(new(ShapeType.Circle, new(), new(8, 0))));
        ui.SelectItem(0); Invoke("Loft"); Check(Current().Volume > 5000); Save("Loft");
        var rod = Sketch.Empty.Add(new(ShapeType.Circle, new(20, 0), new(25, 0))) with { Height = 12 };
        ui.LoadDoc(rod); Invoke("Extrude");
        Invoke("Mirror"); Check(ui.bodies.Length == 2 && Math.Abs(Current().Mesh().Bounds.X + 25) < 1e-5); ui.History(false);
        Invoke("Rectangular"); Check(ui.bodies.Length == 6); ui.History(false);
        Invoke("Circular"); Check(ui.bodies.Length == 6); ui.History(false);
        ui.picked = Array.FindIndex(Current().Faces, f => f.Kind == "cylinder");
        Invoke("Thread"); Check(Current().Volume > 810 && Current().Volume < 835);
        Save("Thread-M10"); Render(ui, "thread.png");
        var pilot = k.Hole(k.Extrude(box, 0, 20, 0).Single(), Plane.XY, 0, 0, 8.5).Single();
        int bore = Array.FindIndex(pilot.Faces, f => f.Kind == "cylinder" && f.Internal);
        var tapped = k.Run(new { op = "Thread", data = new[] { pilot.Data }, face = bore, pitch = 1.5, left = true }).Bodies.Single();
        Check(tapped.Volume > 22660 && tapped.Volume < 22690);
        ui.LoadDoc(box); ui.ChangeBodies("Hole", [pilot]); ui.ChangeBodies("Thread", [tapped], [0]); Save("Thread-left");
        Point[] p = [new(12, 0), new(55, 0), new(57, 2), new(57, 9), new(55, 11), new(31, 11), new(26, 16), new(26, 24), new(24, 26), new(13, 26), new(12, 25)];
        var profile = new Sketch(Plane.XZ, p.Select((a, i) => new Entity(ShapeType.Line, a, p[(i + 1) % p.Length])).ToArray(), 0, 25);
        ui.LoadDoc(profile); Invoke("Revolve");
        var disk = Current(); Check(Math.Abs(disk.Mesh().Bounds.SizeZ - 26) < 1e-5);
        var toolSketch = Sketch.Empty.Add(new(ShapeType.Circle, new(43, 0), new(48.5, 0)));
        var tool = k.Extrude(toolSketch, 0, 16, -2).Single();
        var pattern = k.Run(new { op = "Circular", data = new[] { tool.Data }, axis = new[] { 0, 0, 1 }, origin = new[] { 0, 0, 0 }, count = 8, angle = 360 }).Bodies;
        Check(pattern.Length == 7);
        ui.ChangeBodies("Extrude", [tool]); ui.ChangeBodies("Circular", pattern);
        foreach (var cutter in new[] { tool }.Concat(pattern))
        {
            var res = k.Combine("Cut", disk, cutter).Single();
            ui.ChangeBodies("Cut", [res], [Array.IndexOf(ui.bodies, disk), Array.IndexOf(ui.bodies, cutter)]); disk = res;
        }
        Check(ui.bodies.Length == 1);
        Check(Math.Abs(disk.Bounds[3] - disk.Bounds[0] - 114) < .00001);
        Save("Flange"); k.Step("Flange.step", ui.bodies);
        Check(Math.Abs(k.Import("Flange.step").Single().Volume - disk.Volume) < .01);
        Render(ui, "flange.png");
        ui.dark = true; ui.en = true; ui.LoadFrames(ui.Frames(), "Flange.contour5"); Render(ui, "flange-dark.png");
        SynchronizationContext.SetSynchronizationContext(previous);
    }
}
