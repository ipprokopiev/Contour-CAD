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
        foreach (var axis in new[]{"X","Y","Z"})
        {
            var placed = MetalWindow.PlaceBend(MetalSpec.Blank with { Holes=[[77,50,8]] },plain,-1,axis,30,90);
            var bent = Build(placed);
            Check(Math.Abs(bent.Length-90)<1e-6 && Math.Abs(bent.Bends[0][0]-30)<1e-6);
            Check(Math.Abs(bent.Bodies[0].Bounds[axis=="X"?3:axis=="Y"?4:5]-(axis=="X"?90:100))<.001);
            var moved = Build(MetalWindow.PlaceBend(placed,bent,0,axis,40,-45));
            Check(Math.Abs(moved.Flat.Volume-bent.Flat.Volume)<.001 && moved.Bends[0][3]==-45);
        }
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
            if(name=="MultiReturn")
            {
                Check(m.ExtraLips[2].SequenceEqual(new double[]{-13,5}) && m.LipAngles[2].SequenceEqual(new double[]{75,60,45}));
                Check(System.Text.Json.JsonSerializer.Serialize(m)==System.Text.Json.JsonSerializer.Serialize(dlg.Spec));
            }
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
        var tray = MetalSpec.Tray;
        var pan = Build(tray);
        double ba = Math.PI * 1.4;
        Check(pan.Bends.Length == 4 && pan.Bends.Count(a => a[5] == 1) == 2);
        Check(Math.Abs(pan.Length - (160 + 2 * (25 + ba))) < 1e-6);
        Check(Math.Abs(pan.Flat.Volume - 2 * (16000 + 512 * (25 + ba))) < 1e-4);
        Check(Math.Abs(pan.Bodies[0].Volume - 2 * (16000 + 512 * (25 + Math.PI * 1.5))) < 1e-4);
        var mixed = Build(tray with { Flanges = [[23, 60], [0, 90], [15, -45], [12, 90]], Table = [[90, 5]] });
        Check(mixed.Bends.Length == 3 && mixed.Bends[0][3] == -45 && mixed.Bends[1][4] == 5);
        var enclosure = MetalSpec.Enclosure;
        var model = Build(enclosure);
        double removed = 2 * (Math.PI * (4 * 9 + 4 * 12.25) + 7 * (4 * 39 + 4 * Math.PI) + 2 * (52 * 8 + 16 * Math.PI) + 28 * 32);
        Check(Math.Abs(pan.Flat.Volume - model.Flat.Volume - removed) < 1e-4);
        Check(Math.Abs(pan.Bodies[0].Volume - model.Bodies[0].Volume - removed) < 1e-4);
        string dxf = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(model.Dxf));
        Check(dxf.Split("\r\nARC\r\n").Length == 19 && dxf.Split("\r\nCIRCLE\r\n").Length == 9);
        Check(dxf.Split("\r\n8\r\nBEND_UP\r\n").Length == 5);
        var stretch = MetalWindow.ResizeWall(enclosure, 0, 35);
        Check(stretch.Holes[0][0] == 52 && stretch.Slots[0][0] == 74 && stretch.Windows[0][0] == 161);
        Check(Math.Abs(Build(stretch).Length - model.Length - 10) < 1e-6);
        var array = MetalWindow.Pattern(MetalSpec.Blank, 1, new Point(20, 25), 16, 5, 3, 2, 25, 30);
        Check(array.Slots.Length == 6 && array.Slots[5].SequenceEqual(new double[] { 70, 55, 16, 5 }));
        Check(Math.Abs(Build(array).Flat.Volume - (18000 - 12 * (55 + 6.25 * Math.PI))) < .001);
        Reject(() => MetalWindow.Pattern(array, 0, new Point(), 6, 0, 10, 10, 10, 10));
        Reject(() => Build(array with { Holes = [[20, 25, 3]] }));
        Reject(() => Build(tray with { Slots = [[30, 80, 20, 6]] }));
        Reject(() => Build(tray with { Windows = [[10, 10, 4, 4]] }));
        Reject(() => Build(tray with { Flanges = [[25, 100], [25, 90], [25, 90], [25, 90]] }));
        var folded = Build(MetalSpec.Bracket with { Holes = [], Slots = [[70, 40, 8, 32]], Windows = [[25, 30, 20, 10]] });
        Check(folded.Bends.Length == 2 && folded.Bodies.Length == 1);
        var outer = Sketch.Empty.Add(new(ShapeType.Rectangle, new(-70, -50), new(90, 50)));
        var drawing = outer.Add(new(ShapeType.Circle, new(0, 0), new(4, 0))).Add(new(ShapeType.Rectangle, new(35, 0), new(65, 20)));
        var blankFromSketch = MetalWindow.FromSketch(drawing, MetalSpec.Blank);
        Check(Math.Abs(Build(blankFromSketch).Flat.Volume - 2 * (16000 - 600 - 16 * Math.PI)) < .001);
        var formed = MetalWindow.FromSketch(drawing, tray);
        Check(Math.Abs(formed.Holes[0][0] - (95 + ba)) < 1e-6);
        Check(Math.Abs(Build(formed).Flat.Volume - pan.Flat.Volume + 2 * (600 + 16 * Math.PI)) < .001);
        Reject(() => MetalWindow.FromSketch(outer.Add(new(ShapeType.Circle, new(89, 0), new(99, 0))), tray));
        Reject(() => MetalWindow.FromSketch(outer.Add(new(ShapeType.Line, new(0, 0), new(0, 5))), tray));
        Example("Enclosure", enclosure, model, false);
        var testPanel = new MetalWindow(ui, false, 0);
        Check(testPanel.ReadSpec().Flanges.Length == 4 && testPanel.ReadSpec().Slots.Length == 9 && testPanel.ReadSpec().Windows.Length == 1);
        testPanel.ShowResult(model, true);
        testPanel.PreviewShape(new Point(420, 185));
        Render(testPanel, "Enclosure-placement.png");
        Check(testPanel.Csv().Length > 150);
        Check(ui.design.Steps[0].Metal.Holes.Length == 8);
        Check(Math.Abs(ui.Build(ui.design, ui.doc).Bodies.Single().Volume - model.Bodies[0].Volume) < .001);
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
        Check(Build(defaultSheet.ReadSpec()).Bends.Length == 0);
        var leftWall=MetalWindow.PlaceBend(MetalSpec.Blank,plain,-1,"Y",29.3,90);
        var photo=MetalWindow.PlaceBend(leftWall,Build(leftWall),-1,"Y",77.3,90);
        var flatPhoto=Build(photo);
        Check(flatPhoto.Bends.Length==2);
        Reject(()=>Build(MetalWindow.PlaceBend(photo,flatPhoto,-1,"Y",49.3,120)));
        Check(Build(MetalWindow.PlaceBend(photo,flatPhoto,-1,"Y",49.3,-120)).Bends.Length==3);
        Check(Build(MetalWindow.PlaceBend(photo,flatPhoto,-1,"X",15,90)).Bends.Length==3);
        var first = MetalWindow.PlaceBend(MetalSpec.Blank,plain,-1,"X",25,90);
        var second = MetalWindow.PlaceBend(first,Build(first),-1,"X",75,-60);
        var pair = Build(second);
        Check(pair.Bends.Length == 2 && Math.Abs(pair.Bends[1][0]-75)<.001);
        Reject(()=>MetalWindow.PlaceBend(second,pair,0,"Y",30,90));
        Reject(()=>MetalWindow.PlaceBend(second,pair,0,"X",74,90));
        var box = MetalSpec.Blank with { Holes=[[45,50,6]] };
        foreach (var (axis,pos) in new[]{("Y",15),("X",15),("X",85),("Y",75)})
        {
            box = MetalWindow.PlaceBend(box,Build(box),-1,axis,pos,90);
            var view=Build(box);
            Check(Math.Abs(view.Length-90)<1e-6 && Math.Abs(view.Outline.Max(p=>p[1])-100)<1e-6);
            Check(view.Bodies.Length==1 && box.Holes[0][0]==45);
        }
        var developed=Build(box);
        Check(box.IsTray && developed.Bends.Length==4 && developed.Bends.Count(b=>b[5]==1)==2);
        var shifted=MetalWindow.PlaceBend(box,developed,0,"X",20,60);
        var changedBox=Build(shifted);
        Check(Math.Abs(changedBox.Bends[0][0]-20)<1e-6 && changedBox.Bends[0][3]==60);
        Check(Math.Abs(changedBox.Bends[3][0]-15)<1e-6 && Math.Abs(changedBox.Bends[2][0]-85)<1e-6);
        Reject(()=>MetalWindow.PlaceBend(box,developed,-1,"X",20,90));
        Reject(()=>Build(MetalWindow.PlaceBend(box,developed,0,"X",50,90)));
        Example("DragBox",box,developed,false);
        var rim = MetalSpec.Tray with { Lips=[8,8,8,8] };
        var rimView=Build(rim);
        Check(rimView.Bends.Length==8 && rimView.WallHandles.Length==8);
        Check(Math.Abs(rimView.Length-pan.Length)<.001 && rimView.Flat.Volume<pan.Flat.Volume);
        Check(rimView.Bodies.Single().Bounds[5]<pan.Bodies.Single().Bounds[5]);
        var outView=Build(rim with { Lips=[-8,0,0,0] });
        Check(outView.Bends.Length==5 && outView.Bends[4][3]==-90 && outView.Bodies[0].Bounds[0]<pan.Bodies[0].Bounds[0]);
        Reject(()=>Build(rim with { Lips=[30,0,0,0] }));
        Example("ReturnBox",rim,rimView,false);
        var tall=MetalSpec.Tray with { Flanges=[[55,90],[55,90],[55,90],[55,90]] };
        var firstLip=MetalWindow.SetReturn(tall,2,0,29,75);
        var nextLip=MetalWindow.SetReturn(firstLip,2,1,-13,60);
        var multi=MetalWindow.SetReturn(nextLip,2,2,5,45);
        var formedLip=Build(multi);
        Check(formedLip.Bends.Length==7 && formedLip.WallHandles.Length==7);
        Check(formedLip.Bends.Skip(4).Select(b=>b[3]).SequenceEqual(new double[]{75,-60,45}));
        Check(Math.Abs(formedLip.Flat.Volume-Build(tall).Flat.Volume)<.001);
        Check(Build(MetalWindow.SetReturn(multi,2,1,0,60)).Bends.Length==5);
        Reject(()=>Build(MetalWindow.SetReturn(tall,0,0,10,180)));
        Reject(()=>Build(MetalWindow.SetReturn(firstLip,2,1,28,90)));
        Example("MultiReturn",multi,formedLip,false);
        defaultSheet.ShowResult(plain,true);
        Render(defaultSheet,"Blank-flat.png");
        var old = Project.Read(Path.Combine(AppContext.BaseDirectory, "Examples", "Hinge.contour6"), k);
        Check(old[0].Plan.Parts.Length == 7);
    }
}
