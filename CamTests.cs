using System.Text;
static partial class Tests
{
    static void CamTests(Studio ui)
    {
        var k = ui.kernel;
        Body Make(ShapeType shape, double x, double y, double X, double Y, double h, double offset) => k.Extrude(Sketch.Empty.Add(new(shape, new(x, y), new(X, Y))), 0, h, offset).Single();
        var body = Make(ShapeType.Rectangle, 0, 0, 120, 80, 16, 0);
        var pocket = Make(ShapeType.Rectangle, 28, 20, 92, 60, 8, 10);
        var edges = Enumerable.Range(0, pocket.Edges.Length).Where(i => Math.Abs(pocket.Edges[i][2] - pocket.Edges[i][^1]) > 7.9).ToArray();
        Check(edges.Length == 4);
        var rounded = k.Modify("Fillet", pocket, edges, 4).Single();
        body = k.Combine("Cut", body, rounded).Single();
        var j = new CamJob { Source = "0.0" };
        foreach (var op in j.Ops.Skip(1))
        {
            var hole = Make(ShapeType.Circle, op.X, op.Y, op.X + 4, op.Y, 14, 4);
            body = k.Combine("Cut", body, hole).Single();
        }
        Check(j.Holes(body).Length == 4);
        var p = new MillPlan(j, body);
        File.WriteAllText("cam-check.txt", $"{p.Path.Count} moves   Gouge {p.MaxGouge}   Rest {p.MaxRest}   Volume {p.Stock.Removed}   {string.Join(",", p.Issues.Select(t => t.Code))}");
        Check(p.Valid);
        Check(p.MaxGouge < .03 && p.MaxRest < .03);
        Check(Math.Abs(p.Stock.Removed - (120 * 80 * 16 - body.Volume)) < 100);
        Check(p.Stock.Level[80 * 240 + 120] == -6 && p.Stock.Level[24 * 240 + 30] == -12);
        Check(p.Stock.AtMove(0).All(z => z == 0));
        Check(p.Path.All(m => !m.Rapid || m.A.Z >= 10 && m.B.Z >= 10));
        Check(p.Path.Last().B.Z == 10);
        Check(p.Path.Zip(p.Path.Skip(1)).All(pair => pair.First.B == pair.Second.A && pair.First.EndTime < pair.Second.EndTime));
        var nc = p.Program(j);
        Check(nc.Contains("G21 G17 G90 G94 G54") && nc.EndsWith("M30\r\n") && nc.Contains("Z-6 ") && nc.Contains("Z-12 "));
        Reject(() => p.Program(j with { Feed = 444 }));
        Reject(() => new MillPlan(j with { Processor = "Unknown" }, body));
        Reject(() => new MillPlan(j with { StepXY = 0 }, body));
        Reject(() => new MillPlan(j with { XTravel = 0 }, body));
        Reject(() => new MillPlan(j with { Ops = [] }, body));
        Reject(() => new MillPlan(j));
        var collision = j with { Clamps = [new(49, 30, 17, 20, 8)] };
        var blocked = new MillPlan(collision, body);
        Check(!blocked.Valid && blocked.Issues.Any(x => x.Code == "clamp"));
        Reject(() => blocked.Program(collision));
        var contact = blocked.Issues.First(x => x.Code == "clamp");
        var motion = blocked.Path[contact.Segment];
        var at = motion.A + contact.Fraction * (motion.B - motion.A);
        Check(contact.Fraction > 0 && contact.Fraction < 1 && at.X > 66 && at.Y < 30 && Math.Abs((at - new Point3D(66, 30, -2)).Length - 4) < .0001);
        Check(blocked.Stock.AtMove(contact.Segment + 1, contact.Fraction, motion).Min() == -2);
        Check(Flag(j with { Diameter = .5, StepXY = .2 }, "resolution"));
        bool Flag(CamJob test, string code) => new MillPlan(test, body).Issues.Any(i => i.Code == code);
        Check(Flag(j with { Clamps = [new(47, 64, 5, 4, 36)] }, "holder"));
        Check(Flag(j with { FeedLimit = 450 }, "speed"));
        Check(Flag(j with { Above = 5 }, "axis"));
        Check(Flag(j with { Flute = 10 }, "reach"));
        Check(Flag(j with { Ops = [j.Ops[0] with { Depth = 7 }] }, "gouge"));
        var standalone = j with { Source = "", Clamps = [], Center = true };
        foreach (var kind in Enum.GetValues<Milling>())
        {
            var settings = standalone with { Ops = [new(kind, 60, 40, 44, 28, 3.5)] };
            var test = new MillPlan(settings); Check(test.Valid && test.Stock.Removed > 0 && test.Path.Min(m => m.B.Z) == -3.5);
            Check(test.Program(settings).Contains("X-") || kind == Milling.Bore);
        }
        void Example(string name, CamJob spec, bool dark)
        {
            var plan = Design.From([body], []) with { Cam = spec };
            Project.Save(name + ".contour9", [new(Sketch.Empty, [body], "CAM", 0, plan)]);
            var reload = Project.Read(name + ".contour9", k); ui.en = ui.dark = dark; ui.LoadFrames(reload, name + ".contour9");
            Render(ui, name + "-model.png");
            var window = new CamWindow(ui);
            var job = window.Read();
            var calculated = new MillPlan(job, reload[0].Bodies[0]);
            Check(calculated.Matches(spec)); Check(calculated.Valid == !dark);
            window.Display(calculated); Render(window, name + ".png");
            if (calculated.Valid)
            {
                File.WriteAllText("VirtualPlate.nc", calculated.Program(job), Encoding.ASCII);
                File.WriteAllText("Setup-BG.txt", window.Report(), new UTF8Encoding(true));
            }
        }
        Example("MillPlate", j, false); Example("MillClamp", collision, true);
        var old = Project.Read(Path.Combine(AppContext.BaseDirectory, "Examples", "Channel.contour7"), k);
        Check(old[0].Plan.Cam == null && old[0].Plan.Steps[0].Metal.Angles.Length == 2);
    }
}



