using System.Windows.Threading;
using System.Windows.Media.Imaging;
static partial class Tests
{
    static void ParametricTests(Studio ui)
    {
        void Invalid(Action a) { try { a(); } catch (FormatException) { Check(true); return; } throw new Exception("Formula accepted"); }
        var math = new Parameters([new("Ширина", "mm", "2.5 cm"), new("B", "mm", "Ширина * cos(60 deg)")]);
        Check(Math.Abs(math.Value("B") - 12.5) < 1e-8);
        Check(math.Value("1 in + 3 mm") == 28.4);
        Check(math.Value("min(Ширина; 80 mm)") == 25);
        Check(math.Value("sqrt(3 mm * 3 mm)") == 3);
        Check(math.Value("5+2^3*2") == 21);
        Check(math.Value("1,25 cm") == 12.5);
        Invalid(() => new Parameters([new("a", "mm", "b"), new("b", "mm", "a")]));
        Invalid(() => math.Value("3 mm + 1 rad"));
        Invalid(() => math.Value("unknown"));
        Invalid(() => math.Value("1/0"));
        Invalid(() => math.Value("sqrt(-1)"));
        var line = new Entity(ShapeType.Line, new(), new(10, 0), Rule.Horizontal);
        var other = new Entity(ShapeType.Line, new(1, 5), new(4, 11));
        var s = Sketch.Empty.Add(line).Add(other);
        Relation fix = new("Fix", 0, Anchor: line.A, Tail: line.B);
        Sketch Solve(params Relation[] rs) => Constraints.Solve(s with { Relations = rs }, math);
        var ortho = Constraints.Solve(Sketch.Empty.Add(line).Add(other with { B = new(10, 5) }) with { Relations = [fix, new("Perpendicular", 1, 0)] }, math);
        Check(Math.Abs(ortho.Items[1].Delta.X) < 1e-5);
        var p = Solve(fix, new("Perpendicular", 1, 0), new("Equal", 1, 0));
        Check(Math.Abs(p.Items[1].Delta.X) < 1e-5 && Math.Abs(p.Items[1].Radius - 10) < 1e-5);
        Check(Math.Abs(Solve(fix, new("Parallel", 1, 0)).Items[1].Delta.Y) < 1e-5);
        Check(Math.Abs(Solve(fix, new("Collinear", 1, 0)).Items[1].A.Y) < 1e-5);
        Check((Solve(fix, new("Midpoint", 1, 0)).Items[1].A - new Point(5, 0)).Length < 1e-5);
        Check((Solve(fix, new("Coincident", 1, 0)).Items[1].A - line.A).Length < 1e-5);
        Check(Math.Abs((Solve(fix, new("Distance", 1, 0, Expr: "B")).Items[1].A - line.A).Length - 12.5) < 1e-5);
        Check(Math.Abs(Vector.AngleBetween(line.Delta, Solve(fix, new("Angle", 0, 1, Expr: "45 deg")).Items[1].Delta) - 45) < 1e-5);
        Reject(() => Solve(fix, new("Fix", 1, Anchor: other.A, Tail: other.B), new("Parallel", 0, 1)));
        s = Sketch.Empty.Add(new(ShapeType.Circle, new(), new(5, 0))).Add(new(ShapeType.Circle, new(15, 4), new(18, 4)));
        var c = Solve(new Relation("Tangent", 0, 1));
        Check(Math.Abs((c.Items[0].A - c.Items[1].A).Length - c.Items[0].Radius - c.Items[1].Radius) < 1e-5);
        c = Solve(new Relation("Concentric", 0, 1)); Check((c.Items[0].A - c.Items[1].A).Length < 1e-6);
        s = s.Add(line); c = Solve(new Relation("Symmetry", 0, 1, 2), new Relation("Fix", 2, Anchor: line.A, Tail: line.B));
        Check(Math.Abs(c.Items[0].A.Y + c.Items[1].A.Y) < 1e-5);
        var prev = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        void Wait(bool fail = false)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            var loop = new DispatcherFrame(); var deadline = DateTime.UtcNow.AddSeconds(50);
            timer.Tick += (_, _) => { if (!ui.Busy || DateTime.UtcNow > deadline) loop.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(loop); timer.Stop();
            if (!fail && ui.testFailure != null) throw ui.testFailure;
            Check(!ui.Busy && (ui.testFailure != null) == fail); ui.testFailure = null;
        }
        void Add(string op, string[] args, int[] options, int[] input, int[] remove, Sketch source = null)
        {
            ui.Record(op, args, options, input, remove, source); Wait();
        }
        ui.en = false; ui.dark = false; ui.testing = true;
        var plate = Sketch.Empty.Add(new Entity(ShapeType.Rectangle, new(-60, -36), new(60, 36)) { Links = new("-W/2", "-H/2", "W", "H") });
        Variable[] variables = [new("W","mm","120","Ширина"),new("H","mm","W * 0.6","Височина"),new("T","mm","12","Дебелина"),
            new("R","mm","H / 8","Радиус"),new("D","mm","W / 5","Централен отвор"),new("Bolt","mm","9","Монтажни отвори"),new("Inset","mm","R + 4 mm","Отстъп")];
        ui.LoadDoc(Sketch.Empty);
        ui.Regenerate(Design.Empty with
        {
            Variables = variables,
            Variants = [
            new("120 × 72",variables),new("150 × 90",variables.Select(v=>v.Name=="W"?v with{Formula="150"}:v).ToArray()),
            new("180 × 108",variables.Select(v=>v.Name=="W"?v with{Formula="180"}:v).ToArray())]
        }, plate, true);
        Check(Constraints.Freedom(ui.doc, new Parameters(variables)) == 0);
        Add("Extrude", ["T", "0"], [0], [], [], plate);
        var baseBody = ui.bodies[0];
        var vertical = Enumerable.Range(0, baseBody.Edges.Length).Where(i => Math.Abs(baseBody.Edges[i][2] - baseBody.Edges[i][5]) > 11).ToArray();
        Add("Fillet", ["R"], vertical, [0], [0]);
        var boss = plate.Add(new Entity(ShapeType.Circle, new(), new(20, 0)) { Links = new("=0", "=0", "D + 16 mm") });
        Add("ExtrudeJoin", ["T + 1 mm", "T - 1 mm"], [1], [0], [0], boss);
        Add("Hole", ["0", "0", "D"], [0], [0], [0]);
        foreach (string x in new[] { "W/2 - Inset", "Inset - W/2" }) foreach (string y in new[] { "H/2 - Inset", "Inset - H/2" })
                Add("Hole", [x, y, "Bolt"], [0], [0], [0]);
        Project.Save("Parametric.contour5", ui.Frames());
        var saved = Project.Read("Parametric.contour5", ui.kernel); ui.LoadFrames(saved, "Parametric.contour5");
        Check(ui.design.Steps.Length == 8 && ui.design.Variables.Length == 7 && ui.design.Variants.Length == 3);
        Render(ui, "plate.png"); var win = ui.ParameterWindow();
        var root = (FrameworkElement)win.Content; root.Measure(new Size(970, 700)); root.Arrange(new Rect(0, 0, 970, 700)); root.UpdateLayout();
        var bmp = new RenderTargetBitmap(970, 700, 96, 96, PixelFormats.Pbgra32); bmp.Render(root);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using (var file = File.Create("fx.png")) png.Save(file);
        var source = ui.design;
        var updated = source with { Variables = source.Variables.Select(v => v.Name == "W" ? v with { Formula = "150" } : v).ToArray() };
        IEnumerable<DependencyObject> Controls(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                yield return child;
                foreach (var nested in Controls(child)) yield return nested;
            }
        }
        var editor = Controls(root).OfType<TextBox>().First(t => t.Text == "120");
        editor.Text = "150";
        var confirm = Controls(root).OfType<Button>().Single(b => b.Content?.ToString() == "Приложи и преизчисли");
        confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Wait();
        Check(ui.design.Variables[0].Formula == "150");
        var body = ui.bodies.Single();
        Check(Math.Abs(body.Bounds[3] - 75) < .00001 && Math.Abs(body.Bounds[4] - 45) < .00001);
        double expected = (150 * 90 - (4 - Math.PI) * 11.25 * 11.25 - 4 * Math.PI * 4.5 * 4.5) * 12 + Math.PI * (23 * 23 - 2 * 15 * 15) * 12;
        Check(Math.Abs(body.Volume - expected) < .01);
        ui.History(false); Check(Math.Abs(ui.bodies[0].Bounds[3] - 60) < .0001);
        ui.History(true); Check(ui.bodies[0] == body);
        ui.Regenerate(updated with { Variables = updated.Variables.Select(v => v.Name == "R" ? v with { Formula = "500" } : v).ToArray() }, ui.doc); Wait(true);
        Check(ui.bodies[0] == body && ui.design.Variables[3].Formula == "H / 8");
        ui.en = true; ui.dark = true; ui.LoadFrames(ui.Frames(), "Parametric.contour5"); Render(ui, "updated.png");
        var quick = Controls((FrameworkElement)ui.Content).OfType<TextBox>().First(t => t.Text == "150");
        quick.Text = "180"; ui.apply(); Wait();
        Check(Math.Abs(ui.bodies.Single().Bounds[3] - 90) < 1e-6);
        ui.SelectItem(0); ui.primary.Text = "W - 10 mm"; ui.apply(); Wait();
        Check(Math.Abs(ui.bodies.Single().Bounds[3] - 80) < 1e-6);
        ui.Command("Constraints"); Render(ui, "constraints.png");
        var rod = Sketch.Empty.Add(new Entity(ShapeType.Circle, new(36, 0), new(40, 0)) { Links = new("Pitch", "=0", "8 mm") });
        ui.LoadDoc(Sketch.Empty); ui.Regenerate(Design.Empty with { Variables = [new("Pitch", "mm", "36"), new("N", "1", "8"), new("Height", "mm", "18")] }, rod);
        Add("Extrude", ["Height", "0"], [0], [], [], rod);
        Add("Circular", ["0", "0", "0", "N", "360 deg"], [2], [0], []);
        Check(ui.bodies.Length == 8);
        ui.Suppress(1); Wait(); Check(ui.bodies.Length == 1);
        ui.Suppress(1); Wait(); Check(ui.bodies.Length == 8);
        ui.MoveStep(1, -1); Wait(true); Check(ui.design.Steps[1].Op == "Circular");
        ui.Suppress(0); Wait(true); Check(ui.bodies.Length == 8);
        Project.Save("Pattern.contour5", ui.Frames());
        ui.Regenerate(ui.design with { Variables = [new("Pitch", "mm", "48"), new("N", "1", "12"), new("Height", "mm", "24")] }, ui.doc); Wait();
        Check(ui.bodies.Length == 12 && Math.Abs(ui.bodies[0].Bounds[3] - 52) < .0001);
        ui.LoadDoc(Sketch.Empty.Add(line).Add(other)); ui.SelectItem(1); ui.Command("Constraints");
        var type = Controls((FrameworkElement)ui.Content).OfType<ComboBox>().Single();
        type.SelectedItem = "Perpendicular";
        var add = Controls((FrameworkElement)ui.Content).OfType<Button>().Single(b => b.Content?.ToString() == "＋   Add");
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(ui.doc.Relations.Length == 1 && Math.Abs(Vector.Multiply(ui.doc.Items[0].Delta, ui.doc.Items[1].Delta)) < 1e-6);
        ui.LoadDoc(plate with { Items = [plate.Items[0] with { Links = null }] });
        Add("Extrude", ["10", "0"], [0], [], [], ui.doc);
        Add("Extrude", ["3", "20"], [0], [], [], ui.doc);
        ui.MoveStep(1, -1); Wait();
        Check(ui.bodies.Length == 2 && Math.Abs(ui.bodies[0].Bounds[2] - 20) < .00001);
        SynchronizationContext.SetSynchronizationContext(prev);
    }
}






