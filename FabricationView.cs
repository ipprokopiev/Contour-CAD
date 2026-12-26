using Line = System.Windows.Shapes.Line;
using Polygon = System.Windows.Shapes.Polygon;
using Ellipse = System.Windows.Shapes.Ellipse;
partial class MetalWindow
{
    readonly Grid host = new() { ClipToBounds = true };
    readonly OrthographicCamera cam = new() { NearPlaneDistance = .01, FarPlaneDistance = 1e8, UpDirection = new(0, 0, 1) };
    readonly Canvas cube = new() { Width = 134, Height = 136, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(5) };
    readonly EdgeLayer displayEdges = new();
    readonly Viewport3D scene = new() { IsHitTestVisible = false };
    readonly List<GeometryModel3D> models = [];
    readonly Canvas blank = new() { Width = 840, Height = 610 };
    readonly Viewbox flatView = new() { Margin = new Thickness(10) };
    readonly MatrixTransform sheetTransform = new();
    double yaw = -.92, pitch = .53, eye = 200;
    Point3D focus;
    double patternScale, patternLeft, patternBottom;
    internal static Point PatternPoint(Point p, double l, double b, double scale) => new(Math.Round((p.X - l) / scale, 2), Math.Round((b - p.Y) / scale, 2));
    void InitScene()
    {
        root.Children.Add(host);
        host.Background = app.StagePaint;
        scene.Camera = cam; host.Children.Add(scene); host.Children.Add(lipLayer); host.Children.Add(cube); host.Children.Add(flatView);
        flatView.Child = blank; flatView.RenderTransform = sheetTransform;
        var nav = new WrapPanel { Background = PanelColor, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (name, a, b) in new[] { ("ISO", -.92, .53), ("XY", -Math.PI / 2, 1.57079), ("XZ", -Math.PI / 2, 0), ("YZ", 0d, 0d) })
            Tool(nav, name, () => { if (flat) { Run("view", false); } yaw = a; pitch = b; FitModel(); });
        Tool(nav, T("Побери", "Fit"), () => { if (flat) DrawFlat(); else FitModel(); });
        host.Children.Add(nav);
        PreviewKeyDown += (_, e) => { if(e.Key==Key.Escape && picking>=0 && measured is { } old){MeasureCut(old.center,old.skip);pinnedCut=true;e.Handled=true;return;} if(e.Key==Key.Escape && pinnedCut && distanceInput==null){ClearDistances();e.Handled=true;return;} if (e.Key == Key.Escape && (placing || bendMode)) { EndPlacement(); status.Text = T("Разгъвка", "Flat pattern"); e.Handled = true; } };
        Point prev = default;
        host.MouseDown += (_, e) =>
        {
            if (cube.IsMouseOver || nav.IsMouseOver || Mouse.Captured is System.Windows.Controls.Primitives.Thumb) return;
            if(picking>=0 && e.ChangedButton==MouseButton.Left){PickAt(e.GetPosition(blank));e.Handled=true;return;}
            if(distances.IsMouseOver)return;
            if(!frame && flat && PaletteClick(e)){e.Handled=true;return;}
            if(flat && !running && e.ChangedButton==MouseButton.Left)
            {
                if(distanceInput!=null)ClearDistances();
                if(HoverCut(e.GetPosition(blank)))
                {
                    PaletteState(0); pinnedCut=true; placing=false; StopBend(); guide.Data=null; host.Cursor=null;
                    status.Text=T("X или Y за преместване · ▾ за избор на ориентир · Esc за отказ","Click X or Y to move · Esc to deselect");
                    e.Handled=true;return;
                }
                ClearDistances();
            }
            if (bendMode && flat && e.ChangedButton == MouseButton.Left) { StartBend(e.GetPosition(blank)); e.Handled = true; return; }
            if (placing && flat && e.ChangedButton is MouseButton.Left or MouseButton.Right) { PlaceHole(e.GetPosition(blank), e.ChangedButton == MouseButton.Right); e.Handled = true; return; }
            displayEdges.Restore(); prev = e.GetPosition(host); host.CaptureMouse();
            if (frame && e.ChangedButton == MouseButton.Left && VisualTreeHelper.HitTest(scene, prev) is RayMeshGeometry3DHitTestResult hit && hit.ModelHit is GeometryModel3D gm) Highlight(models.IndexOf(gm));
        };
        host.LostMouseCapture += (_, _) => displayEdges.Restore();
        host.MouseUp += (_, e) => {
            if (dragBend && e.ChangedButton == MouseButton.Left) DropBend(e.GetPosition(blank));
            host.ReleaseMouseCapture();
        };
        host.LostMouseCapture += (_, _) => { dragBend = false; if (bendMode) guide.Data = null; };
        host.MouseLeave += (_, _) => { if(!pinnedCut)ClearDistances(); if(rejectedPosition==null) guide.Data=null; };
        host.MouseMove += (_, e) =>
        {
            if(!frame && flat && PaletteMove(e.GetPosition(blank)))return;
            if(flat && !running && !host.IsMouseCaptured)
            {
                if(pinnedCut || distances.IsMouseOver)return;
                if(HoverCut(e.GetPosition(blank))){guide.Data=null;return;}
            }
            if (dragBend) { ClearDistances(); TraceBend(e.GetPosition(blank)); return; }
            if (placing && flat && !running && !host.IsMouseCaptured)
            {
                if (nav.IsMouseOver) { ClearDistances(); guide.Data = null; } else PreviewShape(e.GetPosition(blank));
            }
            if (!host.IsMouseCaptured) return;
            var now = e.GetPosition(host); var d = now - prev; prev = now;
            if (flat) { var m = sheetTransform.Matrix; m.Translate(d.X, d.Y); sheetTransform.Matrix = m; return; }
            displayEdges.Navigate();
            if (e.MiddleButton == MouseButtonState.Pressed)
            {
                var right = Vector3D.CrossProduct(cam.LookDirection, cam.UpDirection); right.Normalize();
                var up = Vector3D.CrossProduct(right, cam.LookDirection); up.Normalize();
                focus += (-d.X * right + d.Y * up) * (cam.Width / Math.Max(1, host.ActualWidth));
            }
            else { yaw += d.X * .009; pitch = pitch + d.Y * .009; }
            Look();
        };
        host.MouseWheel += (_, e) =>
        {
            if(distanceInput!=null || picking>=0)return;
            double k = Math.Pow(1.13, e.Delta / 120.0);
            if (flat)
            {
                var p = e.GetPosition(flatView); var m = sheetTransform.Matrix;
                if (m.M11 * k > .25 && m.M11 * k < 15) { m.ScaleAtPrepend(k, k, p.X, p.Y); sheetTransform.Matrix = m; }
                if(measured is { } value) { bool keep=pinnedCut;MeasureCut(value.center,value.skip);pinnedCut=keep; }
            }
            else { displayEdges.Navigate(true); cam.Width = Math.Clamp(cam.Width / k, .01, 1e7); PositionLips(); }
        };
        host.SizeChanged += (_, _) => { if (!flat) FitModel(); };
    }
    void Look()
    {
        var v = new Vector3D(Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch));
        cam.Position = focus + eye * v; cam.LookDirection = -v;
        app.NavCube(v, cube, yaw, pitch, cam, (a, b) => { yaw = a; pitch = b; FitModel(); }, (a,b) => { yaw = a; pitch = b; Look(); });
        PositionLips();
    }
    void FitModel()
    {
        if (models.Count == 0) return;
        var box = Rect3D.Empty;
        foreach (var item in models) box.Union(item.Bounds);
        focus = new(box.X + box.SizeX / 2, box.Y + box.SizeY / 2, box.Z + box.SizeZ / 2);
        double diameter = new Vector3D(box.SizeX, box.SizeY, box.SizeZ).Length;
        eye = Math.Max(100, diameter * 4);
        cam.Width = diameter * 1.25 * Math.Max(1, host.ActualWidth / Math.Max(1, host.ActualHeight));
        Look();
    }
    void Highlight(int chosen)
    {
        if (last == null) return;
        for (int i = 0; i < models.Count; i++)
        {
            string color = chosen == i ? "#148BE1" : !frame ? "#86AFD0" : i >= last.Cuts.Length ? "#F09B37" : last.Cuts[i].Role switch
            {
                "Leg" => "#7591A7",
                "Brace" => "#48A6B6",
                "ShelfX" or "ShelfY" => "#8CA5B6",
                _ => "#9BBFDC"
            };
            var mat = new MaterialGroup();
            mat.Children.Add(new DiffuseMaterial(Paint(color))); mat.Children.Add(new SpecularMaterial(Paint("#536477"), 38));
            models[i].Material = models[i].BackMaterial = mat;
        }
        if (frame && chosen >= 0 && chosen < last.Cuts.Length)
        {
            var c = last.Cuts[chosen]; status.Text = $"#{c.Id}   {TName(c.Role)}     {Num(c.Length)} mm   /   {c.Angle}°     " + T("Прът ", "Stock ") + c.Bar;
        }
    }
    void DrawSolid()
    {
        scene.Children.Clear(); models.Clear(); displayEdges.Reset();
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(112, 121, 133)));
        group.Children.Add(new DirectionalLight(Colors.White, new(-.45, .65, -1)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(134, 148, 164), new(.7, -1, .4)));
        foreach (var body in last.Bodies)
        {
            var mesh = body.Mesh();
            var model = new GeometryModel3D { Geometry = mesh }; models.Add(model); group.Children.Add(model);
            var b = mesh.Bounds;
            var outline = Studio.OutlineModel(body, Math.Max(b.SizeX, Math.Max(b.SizeY, b.SizeZ)) * .66);
            if (outline != null) displayEdges.Group.Children.Add(outline);
        }
        Highlight(-1); scene.Children.Add(new ModelVisual3D { Content = group }); displayEdges.Attach(scene); FitModel();
    }
    void DrawFlat()
    {
        if (last?.Flat == null) return;
        sheetTransform.Matrix = Matrix.Identity; blank.Children.Clear();
        double scale = Math.Min(670 / last.Length, 410 / SheetWidth), w = last.Length * scale, h = SheetWidth * scale;
        double l = 420 - w / 2, b = 280 + h / 2;
        patternScale = scale; patternLeft = l; patternBottom = b;
        Point P(double x, double y) => new(l + scale * x, b - scale * y);
        var ink = Paint(app.dark ? "#E8F3FF" : "#154563");
        void Text(string s, double x, double y, Brush brush, double size = 17)
        {
            var text = new TextBlock { Text = s, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = brush };
            text.Measure(new Size(999, 999)); Canvas.SetLeft(text, x - text.DesiredSize.Width / 2); Canvas.SetTop(text, y - text.DesiredSize.Height / 2); blank.Children.Add(text);
        }
        void Stroke(double x, double y, double X, double Y, Brush brush, bool dash = false)
        {
            var line = new Line { X1 = x, Y1 = y, X2 = X, Y2 = Y, Stroke = brush, StrokeThickness = dash ? 2.3 : 1.5 };
            if (dash) line.StrokeDashArray = new DoubleCollection { 7, 3 }; blank.Children.Add(line);
        }
        var shape = new Polygon { Fill = Paint(app.dark ? "#ACCDE4" : "#FAFCFF"), Stroke = Paint("#245574"), StrokeThickness = 2.4 };
        foreach (var point in last.FlatPaths?[0] ?? last.Outline) shape.Points.Add(P(point[0], point[1])); blank.Children.Add(shape);
        foreach (var hole in Spec.Holes)
        {
            var center = P(hole[0], hole[1]); double d = hole[2] * scale;
            var e = new Ellipse { Width = d, Height = d, Fill = Paint(app.dark ? "#263D50" : "#DBE7F1"), Stroke = Paint("#245574"), StrokeThickness = 2 };
            Canvas.SetLeft(e, center.X - d / 2); Canvas.SetTop(e, center.Y - d / 2); blank.Children.Add(e);
        }
        foreach (var cut in Spec.Slots)
        {
            var center = P(cut[0], cut[1]); double cw = cut[2] * scale, ch = cut[3] * scale;
            double radius = Spec.Slots.Contains(cut) ? Math.Min(cw, ch) / 2 : 0;
            var box = new System.Windows.Shapes.Rectangle { Width = cw, Height = ch, RadiusX = radius, RadiusY = radius, Fill = Paint(app.dark ? "#263D50" : "#DBE7F1"), Stroke = Paint("#245574"), StrokeThickness = 1.6 };
            Canvas.SetLeft(box, center.X - cw / 2); Canvas.SetTop(box, center.Y - ch / 2); blank.Children.Add(box);
        }
        foreach(var path in last.FlatPaths?.Skip(1) ?? [])
        {
            var poly=new Polygon { Fill=Paint(app.dark?"#263D50":"#DBE7F1"),Stroke=Paint("#245574"),StrokeThickness=1.6 };
            foreach(var pt in path)poly.Points.Add(P(pt[0],pt[1]));
            blank.Children.Add(poly);
        }
        foreach(var mark in Spec.Marks)
        {
            var a=P(mark[0],mark[1]);var end=P(mark[2],mark[3]);
            Stroke(a.X,a.Y,end.X,end.Y,Paint("#07866D"));
        }
        double prev = -100;
        foreach (var v in last.Bends)
        {
            var a = Horizontal(v) ? P(v[1], v[0]) : P(v[0], v[1]); var end = Horizontal(v) ? P(v[2], v[0]) : P(v[0], v[2]);
            var color = Paint(v[3] > 0 ? "#047ED2" : "#CB4E24");
            Stroke(a.X, a.Y, end.X, end.Y, color, true);
            if (Horizontal(v)) Text((v[3] > 0 ? "↑ " : "↓ ") + Num(Math.Abs(v[3])) + "°", l + w + 35, a.Y, app.dark ? ink : color, 15);
            else if (Spec.IsTray || a.X - prev > 71) { Text((v[3] > 0 ? "↑ " : "↓ ") + Num(Math.Abs(v[3])) + "°", a.X, b - h - 25, app.dark ? ink : color); prev = a.X; }
        }
        Stroke(l, b + 40, l + w, b + 40, ink); Stroke(l - 34, b, l - 34, b - h / 2 + 13, ink); Stroke(l - 34, b - h / 2 - 13, l - 34, b - h, ink);
        foreach (double x in new[] { l, l + w }) Stroke(x, b + 6, x, b + 48, ink);
        foreach (double y in new[] { b, b - h }) Stroke(l - 42, y, l - 6, y, ink);
        Text(Num(last.Length) + " mm", 420, b + 58, ink); Text(Num(SheetWidth), l - 38, b - h / 2, ink, 15);
        guide.Data = null; blank.Children.Add(guide);
        Grips();
        ClearDistances(); blank.Children.Add(distances);
    }
    internal void ShowResult(Result data, bool unfolded)
    {
        last = data; flat = unfolded; summary.Children.Clear();
        scene.Visibility = cube.Visibility = flat ? Visibility.Collapsed : Visibility.Visible;
        flatView.Visibility = flat ? Visibility.Visible : Visibility.Collapsed;
        if(!frame) RefreshElements();
        BuildLips();
        if (flat) DrawFlat(); else DrawSolid();
        void Head(string s) => Heading(s, summary);
        void Info(string s) => Note(summary, s);
        if (!frame)
        {
            Head(T("РАЗГЪВКА   /   mm", "FLAT PATTERN   /   mm"));
            summary.Children.Add(new TextBlock { Text = Num(last.Length) + " × " + Num(SheetWidth), FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = TextColor });
            Info($"t {Num(Spec.T)}    R {Num(Spec.R)}    K {Num(Spec.K)}");
            Info(T("Отвори   ", "Holes   ") + Spec.Holes.Length + "    ·    " + T("Сгъвки   ", "Bends   ") + last.Bends.Length);
            Info(T("Прорези ", "Slots ") + Spec.Slots.Length + "  ·  " + T("Прозорци ", "Windows ") + Spec.Windows.Length);
            Info(T("Нетна площ   ", "Net area   ") + Num(last.Flat.Volume / Spec.T / 100) + " cm²\n" + T("Маса ≈ ", "Mass ≈ ") + Num(last.Flat.Volume * Spec.Density / 1000000) + " kg");
            Head(T("ЛИНИИ НА ОГЪВАНЕ", "BEND LINES"));
            for (int i = 0; i < last.Bends.Length; i++)
            {
                var a = last.Bends[i]; var color = a[3] > 0 ? "#1686C6" : "#CA632F";
                var entry = new StackPanel { Margin = new Thickness(8, 3, 4, 3) };
                entry.Children.Add(new TextBlock { Text = $"{i + 1}     " + (a[3] > 0 ? "↑   " : "↓   ") + Num(Math.Abs(a[3])) + (Horizontal(a) ? "°     Y " : "°     X ") + Num(a[0]), FontWeight = FontWeights.SemiBold });
                entry.Children.Add(new TextBlock { Text = T("Добавка  ", "Allowance  ") + Num(a[4]) + " mm", FontSize = 12 });
                summary.Children.Add(new Border { Child = entry, BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Paint(color), Margin = new Thickness(1, 5, 0, 5) });
            }
            Head(T("СЛОЕВЕ   /   DXF", "LAYERS   /   DXF"));
            Info("CUT    ·    " + T("Контур", "Outline") + "\n↑  BEND_UP\n↓  BEND_DOWN");
            Info(T("Начало X, Y долу вляво. Дължините са по неутралния слой.", "X, Y origin at bottom left. Lengths follow the neutral layer."));
            status.Text = (flat ? T("Разгъвка", "Flat pattern") : T("Сгънат детайл", "Folded sheet")) + "     /     " + Num(last.Length) + " × " + Num(SheetWidth) + " mm      ·      " + T("Колело за мащабиране", "Wheel to zoom");
        }
        else
        {
            Head(T("РАЗКРОЙ   /   mm", "CUT LIST   /   mm"));
            Info($"{ProfileLabel()} × {Num(Spec.T)}     ·     {last.Cuts.Length} " + T("детайла", "pieces"));
            double total = last.Cuts.Sum(c => c.Length);
            Info(T("Пръти   ", "Bars   ") + last.Free.Length + " × " + Num(Spec.Stock) + "\n" + T("Остатък   ", "Offcuts   ") + Num(last.Free.Sum()) + " mm\n" + T("Шевове   ", "Welds   ") + (last.Bodies.Length - last.Cuts.Length));
            for (int i = 0; i < last.Free.Length; i++)
            {
                Head(T("ПРЪТ ", "BAR ") + (i + 1) + "    /    " + T("ост. ", "left ") + Num(last.Free[i]));
                var bar = new Grid { Height = 9, Background = Paint("#CEDCE6"), Margin = new Thickness(3, 3, 3, 6) };
                summary.Children.Add(bar);
                foreach (var c in last.Cuts.Where(c => c.Bar == i + 1).OrderByDescending(c => c.Length))
                {
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c.Length + c.Loss, GridUnitType.Star) });
                    var strip = new Border { Background = Paint(c.Id % 2 == 0 ? "#118DB0" : "#326A98"), Margin = new Thickness(0, 0, 1, 0) };
                    Grid.SetColumn(strip, bar.ColumnDefinitions.Count - 1); bar.Children.Add(strip);
                    var btn = Tool(summary, $"{c.Id}  {TName(c.Role)}   {Num(c.Length)}   {c.Angle}°", () => Highlight(c.Id - 1));
                    btn.HorizontalContentAlignment = HorizontalAlignment.Left; btn.Padding = new Thickness(5, 3, 5, 3);
                }
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(last.Free[i], GridUnitType.Star) });
            }
            status.Text = T("Профили   ", "Members   ") + Num(total) + " mm      /      " + T("Загуби от срезове   ", "Kerf loss   ") + Num(last.Cuts.Sum(c => c.Loss)) + " mm      /      " + T("Използваемост   ", "Yield   ") + Num(100 * total / (last.Free.Length * Spec.Stock)) + "%";
        }
    }
}
