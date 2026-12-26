using System.Windows.Threading;
static partial class Tests
{
    static void PumpUntil(Func<bool> done)
    {
        if (done()) return;
        var loop = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        var deadline = DateTime.UtcNow.AddSeconds(35);
        timer.Tick += (_, _) => { if (done() || DateTime.UtcNow > deadline) loop.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(loop); timer.Stop();
        if (!done()) throw new TimeoutException("Preview or rebuild");
    }
    static void PullTests()
    {
        var old = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var ui = new Studio { testing = true };
        try
        {
            var k = ui.kernel;
            Sketch Rect(double x, double y, double w, double d) => Sketch.Empty.Add(new(ShapeType.Rectangle, new(x, y), new(x + w, y + d)));
            var block = Rect(-30, -20, 60, 40);
            var boss = Sketch.Empty.Add(new(ShapeType.Circle, new(), new(10, 0))) with { Height = 18 };
            var slab = k.Extrude(block, 0, 10, 0).Single();
            var round = k.Extrude(boss, 0, 18, 0).Single();
            var touch = k.Extrude(boss, 0, 10, 10).Single();
            var corner = k.Extrude(Rect(8, 8, 2, 2), 0, 10, 0).Single();
            Check(k.Contacts(round, [slab, corner]).SequenceEqual(new[] { 2, 0 }));
            Check(k.Contacts(touch, [slab])[0] == 1);
            var upper = k.Extrude(block, 0, 4, 12).Single();
            var pieces = k.PullBoolean("Cut", [slab, upper], round);
            Check(pieces.Length == 2 && Math.Abs(pieces.Sum(p => p.Volume) - (2400 - Math.PI * 100) * 14) < .001);
            Check(Math.Abs(k.PullBoolean("Join", [slab, upper], round).Single().Volume - (33600 + Math.PI * 400)) < .001);
            Check(Math.Abs(k.PullBoolean("Intersect", [slab, upper], round).Sum(b => b.Volume) - Math.PI * 1400) < .001);
            void Show(Sketch s, params Body[] bodies)
            {
                ui.LoadFrames([new(s, bodies, "Sketch", bodies.Length - 1, Design.From(bodies, []))], "Pull");
                ui.ShowModel(); Render(ui, "preview-start.png");
            }
            void Wait() { PumpUntil(() => ui.pull.Ready && ui.pull.Result.Length > 0); }
            void Apply()
            {
                ui.apply(); PumpUntil(() => !ui.Busy);
                if (ui.testFailure != null) throw ui.testFailure;
                Check(ui.model && ui.pull == null);
            }
            var sketch=Rect(0,0,92,58).Add(new(ShapeType.Rectangle,new(0,38),new(20,58)))
                .Add(new(ShapeType.Line,new(20,0),new(20,58))).Add(new(ShapeType.Circle,new(20,38),new(25,38)));
            var regions=k.Regions(sketch).Regions;
            Check(regions.Length==6);
            var small=Enumerable.Range(0,6).Where(i=>regions[i][0].All(p=>Math.Abs(p[0]-20)<=5.001 && Math.Abs(p[1]-38)<=5.001)).ToArray();
            Check(small.Length==3);
            Check(Math.Abs(k.Regions(sketch,small,-4,2).Bodies.Single().Volume-100*Math.PI)<.001);
            var islands=Rect(0,0,10,10).Add(new(ShapeType.Circle,new(20,20),new(22,20)));
            Show(islands);ui.pull.SelectRegions([0,1]);ui.pull.height.Text="25";Wait();Check(ui.pull.Result.Length==2);Apply();
            Check(ui.bodies.Length==2);
            Show(sketch);Render(ui,"PickRegions.png");
            ui.pull.SelectRegions(Enumerable.Range(0,6).Except(small).ToArray());
            Check(!ui.pull.Ready && ui.pull.dimension.Visibility==Visibility.Visible);
            Render(ui,"ProfileStart.png");
            ui.pull.dimension.SetCurrentValue(TextBox.TextProperty,"25");Wait();
            Check(ui.pull.height.Text=="25");
            Check(Math.Abs(ui.pull.Result.Single().Volume-(92*58-25*Math.PI)*25)<.001);
            Render(ui,"SelectedRegions.png");Apply();
            Project.Save("Regions.contour9",ui.Frames());
            Check(Project.Read("Regions.contour9",k).Last().Plan.Steps.Last().Regions.Length==3);
            Show(boss, slab, upper); Wait();
            Project.Save("PullPlates.contour9", ui.Frames());
            var plates = Project.Read("PullPlates.contour9", k);
            Check(plates.Last().Sketch.Profile == 0 && plates.Last().Bodies.Length == 2);
            ui.LoadFrames(plates, "PullPlates.contour9"); ui.ShowModel(); Render(ui, "PullStart.png"); Wait();
            var view = ui.pull;
            Render(ui, "PullPrompt.png");
            Check(view.Hits.SequenceEqual(new[] { 2, 2 }));
            var origin = new Point(91, view.Host.ActualHeight - 99);
            foreach (var p in new[] { Plane.XY, Plane.XZ, Plane.YZ })
            {
                var direction = view.Axis(boss with { Plane = p });
                direction.Normalize();
                var point = origin + direction * (p == Plane.XZ ? -38 : 38);
                var hit = VisualTreeHelper.HitTest(view.Host, point)?.VisualHit as FrameworkElement;
                if (hit?.Tag is not int id || id != (int)p) throw new Exception($"Axis {p}, hit {hit} {hit?.Tag}, point {point}, host {view.Host.RenderSize}");
                Check(hit.IsHitTestVisible);
            }
            view.BeginDrag(-1, new());
            view.MoveDrag(new Point() + view.Axis(boss) * (-9.75 * view.Scale), true);
            view.FinishDrag(); Wait();
            Check(view.Hits.SequenceEqual(new[] { 2, 0 }) && Math.Abs(view.Result[0].Volume - Math.PI * 825) < .001);
            view.height.Text = "18"; Wait();
            view.Choose("Cut"); Wait(); Render(ui, "PullCut.png");
            Check(view.Selection().Length == 2 && view.Result.Length == 2);
            var toggle = (CheckBox)view.targets.Children[1]; toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Wait();
            Check(view.Selection().SequenceEqual(new[] { 0 }));
            Apply();
            Check(ui.bodies.Length == 2 && Math.Abs(ui.bodies[0].Volume - 9600) < .001);
            Check(Math.Abs(ui.bodies[1].Volume - (2400 - Math.PI * 100) * 10) < .001);
            ui.History(false); Check(ui.bodies[0].Volume == slab.Volume);
            ui.History(true); Check(ui.design.Steps.Last().Op == "ExtrudeCut");
            Show(boss, slab, upper); Wait(); ui.pull.Choose("Join"); Wait();
            Render(ui, "PullJoin.png"); Apply();
            Check(ui.bodies.Length == 1 && ui.design.Steps.Last().Inputs.Length == 2);
            Project.Save("PullJoin.contour9", ui.Frames());
            var reload = Project.Read("PullJoin.contour9", k).Last();
            Check(Math.Abs(ui.Build(reload.Plan, reload.Sketch).Bodies.Single().Volume - (33600 + Math.PI * 400)) < .001);
            Show(block); Wait(); view = ui.pull;
            foreach (var p in new[] { Plane.XY, Plane.XZ, Plane.YZ })
            {
                foreach (var h in new[] { 24d, -16d })
                {
                    var sk = block with { Plane = p };
                    view.BeginDrag((int)p, new Point());
                    view.MoveDrag(new Point() + view.Axis(sk) * (h * view.Scale), false);
                    view.FinishDrag(); Wait();
                    var body = view.Result.Single();
                    var tip = sk.World(new(), h);
                    int axis = p == Plane.XY ? 2 : p == Plane.XZ ? 1 : 0;
                    double pos = new[] { tip.X, tip.Y, tip.Z }[axis];
                    Check(Math.Abs(body.Bounds[axis] - Math.Min(pos, 0)) < 1e-5 && Math.Abs(body.Bounds[axis + 3] - Math.Max(pos, 0)) < 1e-5);
                }
            }
            Render(ui, "PullAxis.png"); Apply();
            Check(ui.doc.Plane == Plane.XY && ui.design.Steps.Last().Options[1] == (int)Plane.YZ);
            Check(Math.Abs(ui.Build(ui.design, ui.doc).Bodies.Single().Bounds[0] + 16) < 1e-6);
            ui.en = ui.dark = true; Show(boss, slab); view = ui.pull;
            view.height.Text = "18"; view.offset.Text = "10"; Wait(); Check(view.Hits[0] == 1);
            view.Choose("Join"); Wait(); Render(ui, "PullTouch.png");
            view.height.Text = "-3"; view.height.Text = "-4"; view.height.Text = "-6"; Wait();
            Check(view.Hits[0] == 2);
            view.Choose("Cut"); Wait();
            Check(Math.Abs(view.Result[0].Volume - (24000 - Math.PI * 600)) < .001);
            view.height.Text = "0"; Check(!view.Ready);
            ui.Command(""); Check(ui.pull == null && ui.bodies.Single() == slab);
            var face = Array.FindIndex(slab.Faces, f => f.Kind == "plane" && f.Normal[2] > .99);
            var wall = boss with { Base = Support.From(slab, face) };
            Show(wall, slab); view = ui.pull; Check(view.plane == null);
            view.height.Text = "-6"; Wait(); Check(view.Hits[0] == 2);
            view.Choose("Cut"); Wait(); Apply();
            Check(Math.Abs(ui.bodies.Single().Volume - (24000 - Math.PI * 600)) < .001);
        }
        finally
        {
            ui.pull?.Stop(); ui.kernel.Dispose();
            SynchronizationContext.SetSynchronizationContext(old);
        }
    }
}
