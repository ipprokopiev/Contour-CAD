using System.Windows.Threading;
using System.Text;
class AssemblyWindow : Workbench
{
    internal Occurrence[] Parts;
    internal SheetSettings Sheet;
    int at;
    readonly Stack<Occurrence[]> undo = new(), redo = new();
    readonly EdgeLayer displayEdges = new();
    readonly Dictionary<string, MaterialGroup> partMaterials = new();
    readonly Viewport3D scene = new() { ClipToBounds = true, IsHitTestVisible = false };
    readonly OrthographicCamera camera = new() { NearPlaneDistance = .01, FarPlaneDistance = 1e10 };
    readonly List<GeometryModel3D> models = new(), outlines = new();
    readonly Dictionary<string, GeometryModel3D> edgeCache = new();
    readonly Canvas cube = new() { Width = 134, Height = 136, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(7) };
    readonly Dictionary<string, MeshGeometry3D> meshes = new();
    readonly StackPanel tree = new(), report = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly Slider motion = new() { Width = 220, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
    readonly TextBlock reading = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 78 };
    readonly TextBox gap;
    readonly Button play;
    readonly ComboBox add;
    readonly HashSet<int> hits = new();
    Func<Occurrence> draft;
    TextBox value;
    bool updating, explode;
    double az = -30, el = 36, distance = 100, sign = 1, spread;
    Point3D center;
    int mating;
    Point3D anchor;
    Occurrence P => Parts[at];
    string[] Keys => app.design.Keys;
    string[] joints;
    string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
    double Read(TextBox f)
    {
        if (!double.TryParse(f.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v)) throw new InvalidDataException(T("Въведете число.", "Enter a number."));
        return v;
    }
    public AssemblyWindow(Studio studio) : base(studio, studio.en ? "Assembly" : "Сглобка")
    {
        Sheet = app.design.AssemblySheet;
        joints = app.en ? ["Fixed", "Rigid", "Revolute", "Slider", "Cylindrical", "Planar", "Ball"] : ["Неподвижна", "Твърда", "Въртяща", "Плъзгаща", "Цилиндрична", "Равнинна", "Сферична"];
        Parts = app.design.Parts.Length > 0 ? app.design.Parts : Keys.Select((key, i) => new Occurrence(key, T("Детайл ", "Part ") + (i + 1))).ToArray();
        at = Math.Max(0, Array.FindIndex(Parts, p => p.Joint >= 2 && p.Driver < 0));
        Tool(tools, T("✓  Приложи и затвори", "✓  Apply & close"), () => { Apply(); DialogResult = true; }, true);
        Tool(tools, T("Отказ", "Cancel"), Close);
        Tool(tools, "↶", () => History(undo, redo)); Tool(tools, "↷", () => History(redo, undo));
        Tool(tools, T("Съвпадение", "Point mate"), () => { Apply(); if (Parts.Length < 2) throw new InvalidDataException(T("Добавете втори компонент.", "Add a second component.")); mating = 1; status.Text = T("Изберете точка върху синия компонент. Shift избира най-близкия връх на мрежата. Esc за отказ.", "Pick a point on the blue component. Shift snaps to the nearest mesh vertex. Esc cancels."); ClearReport(); RenderScene(); });
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && mating > 0) { mating = 0; Hint(); e.Handled = true; } };
        Tool(tools, T("Разглобен изглед", "Explode"), () => { Apply(); explode = !explode; ClearReport(); Refresh(true); });
        Tool(tools, T("Чертеж", "Drawing"), () => { Apply(); var d = new DrawingWindow(app, T("Сглобка", "Assembly"), Parts, spread, Sheet) { Owner = this }; if (d.ShowDialog() == true) { Sheet = d.Settings; status.Text = T("Изберете „Приложи и затвори“, за да запазите настройките със сглобката.", "Apply and close to retain the sheet settings."); } });
        Tool(tools, "↓  STEP", () => { Apply(); Compute(new { op = "STEP", data = Data(), poses = AssemblyModel.Poses(Parts, Keys, spread) }, r => Save("step", "Assembly", Convert.FromBase64String(r.File))); });
        Tool(tools, T("↓  Спецификация", "↓  Parts list"), Csv);
        var left = new DockPanel { Width = 215, Background = PanelColor, LastChildFill = true };
        Docked(left, Dock.Left);
        var foot = new StackPanel { Margin = new Thickness(9) }; DockPanel.SetDock(foot, Dock.Bottom); left.Children.Add(foot);
        Heading(T("ПРОВЕРКА   /   ПРАГ В mm", "INSPECT   /   GAP IN mm"), foot);
        gap = Field("0.1", foot);
        Tool(foot, T("Провери позицията", "Inspect position"), () => Inspect(false));
        Tool(foot, T("Движение · 11 позиции", "Motion · 11 samples"), () => Inspect(true));
        foot.Children.Add(new ScrollViewer { MaxHeight = 145, Content = report, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        left.Children.Add(new ScrollViewer { Content = tree, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var drive = new WrapPanel { Background = PanelColor, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4) };
        Docked(drive, Dock.Bottom);
        play = Tool(drive, T("▶  Движение", "▶  Drive"), Toggle, true);
        drive.Children.Add(motion); drive.Children.Add(reading);
        Tool(drive, "ISO", () => View(-30, 36)); Tool(drive, "XY", () => View(-90, 89.999)); Tool(drive, "XZ", () => View(-90, 0)); Tool(drive, "YZ", () => View(0, 0));
        add = new ComboBox { ItemsSource = Keys.Select((k, i) => T("Тяло ", "Body ") + (i + 1)).ToArray(), SelectedIndex = Math.Max(0, app.active), Width = 95, Margin = new Thickness(2) };
        var host = new Grid { Background = app.StagePaint };
        root.Children.Add(host); host.Children.Add(scene); host.Children.Add(cube); scene.Camera = camera;
        Point prev = default;
        host.MouseDown += (_, e) =>
        {
            if (cube.IsMouseOver) return;
            displayEdges.Restore(); prev = e.GetPosition(host); if (e.ChangedButton == MouseButton.Left)
            {
                if (VisualTreeHelper.HitTest(scene, prev) is RayMeshGeometry3DHitTestResult h && h.ModelHit is GeometryModel3D g && (models.Contains(g) || outlines.Contains(g)))
                {
                    try
                    {
                        int hit = Math.Max(models.IndexOf(g), outlines.IndexOf(g));
                        if (mating == 0) Select(hit); else MateHit(hit, h);
                    }
                    catch (Exception ex) { Error(ex); }
                }
            }
            else host.CaptureMouse();
        };
        host.LostMouseCapture += (_, _) => displayEdges.Restore();
        host.MouseUp += (_, _) => host.ReleaseMouseCapture();
        host.MouseMove += (_, e) =>
        {
            if (!host.IsMouseCaptured) return;
            displayEdges.Navigate();
            var now = e.GetPosition(host); var d = now - prev; prev = now;
            if (e.MiddleButton == MouseButtonState.Pressed)
            {
                var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection); right.Normalize();
                var up = Vector3D.CrossProduct(right, camera.LookDirection); up.Normalize();
                center += (-d.X * right + d.Y * up) * (camera.Width / Math.Max(1, host.ActualWidth));
            }
            else { az += d.X * .45; el = el + d.Y * .4; }
            CameraUpdate();
        };
        host.MouseWheel += (_, e) => { displayEdges.Navigate(true); camera.Width = Math.Clamp(camera.Width * Math.Pow(1.15, -e.Delta / 120.0), .01, 1e9); };
        host.SizeChanged += (_, _) => Fit();
        motion.ValueChanged += (_, _) => { if (!updating) Move(motion.Value); };
        motion.PreviewKeyDown += (_, e) => { if (!e.IsRepeat) Remember(); };
        motion.PreviewMouseDown += (_, e) => { try { Apply(); Remember(); Fit(true); } catch (Exception ex) { Error(ex); e.Handled = true; } };
        timer.Tick += (_, _) =>
        {
            double next = P.Value + sign * (P.High - P.Low) / 120;
            if (next >= P.High || next <= P.Low) sign *= -1;
            Move(Math.Clamp(next, P.Low, P.High));
        };
        Closed += (_, _) => timer.Stop();
        Refresh(true);
    }
    void MateHit(int index, RayMeshGeometry3DHitTestResult hit)
    {
        if (mating == 1 && index != at || mating == 2 && index == at)
        {
            status.Text = mating == 1 ? T("Посочете точка на избрания компонент.", "Pick the selected component.") : T("Посочете друг компонент.", "Pick a different component."); return;
        }
        // Mesh vertices are expressed in component coordinates, including in exploded view.
        var points = hit.MeshHit.Positions;
        Point3D[] tri = [points[hit.VertexIndex1], points[hit.VertexIndex2], points[hit.VertexIndex3]];
        double[] weights = [hit.VertexWeight1, hit.VertexWeight2, hit.VertexWeight3];
        Point3D point = tri[0] + (tri[1] - tri[0]) * weights[1] + (tri[2] - tri[0]) * weights[2];
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) point = tri.MinBy(p => (p - point).LengthSquared);
        if (mating == 1) { anchor = point; mating = 2; status.Text = T("Изберете съвпадаща точка върху друг компонент. Esc за отказ.", "Pick the matching point on another component. Esc cancels."); return; }
        var copy = Parts.ToArray(); copy[at] = AssemblyModel.Mate(P, index, anchor, point);
        AssemblyModel.Matrices(copy, Keys); explode = false; Change(copy, at);
        status.Text = T("Точките съвпадат. Можете да смените твърдата връзка с въртяща.", "Points aligned. You can change the rigid joint to a revolute joint.");
    }
    string[] Data() => app.bodies.Select(b => b.Data).ToArray();
    void Csv()
    {
        Apply();
        string Escape(string s)
        {
            if ("=+-@".Contains(s.TrimStart().FirstOrDefault())) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        var rows = AssemblyModel.Bom(Parts).Select((row, i) => $"{i + 1};{Escape((string)row[0])};{row[1]}");
        Save("csv", "BOM", Encoding.UTF8.GetBytes("\uFEFF" + T("№;Детайл;Брой", "No;Part;Quantity") + "\r\n" + string.Join("\r\n", rows)));
    }
    void Inspect(bool samples)
    {
        Apply();
        double clearance = Read(gap);
        if (clearance < 0 || clearance > 10000) throw new InvalidDataException("0 … 10000 mm");
        if (samples && !motion.IsEnabled) throw new InvalidDataException(T("Изберете подвижна връзка без задвижващ компонент.", "Select a movable joint without a driver."));
        if (Parts.Length < 2) throw new InvalidDataException(T("Добавете втори компонент.", "Add a second component."));
        explode = false; spread = 0; ClearReport(); RenderScene(); Fit();
        var frames = Enumerable.Range(0, samples ? 11 : 1).Select(i => AssemblyModel.Poses(samples ? AssemblyModel.Sample(Parts, at, i) : Parts, Keys)).ToArray();
        Compute(new { op = "Interference", frames, data = Data(), clearance }, r => ShowHits(r.Hits, samples));
    }
    internal void ShowHits(Clash[] result, bool samples)
    {
        ClearReport();
        int worst = -1;
        if (samples && result.Length > 0)
        {
            worst = result.OrderByDescending(x => x.Volume).ThenBy(x => x.Gap).First().Step;
            Remember(); Move(AssemblyModel.Sample(Parts, at, worst)[at].Value); Fit();
        }
        foreach (var h in result)
        {
            string info = h.Volume > 0 ? $"{h.Volume:0.#####} mm³" : h.Gap > 1e-6 ? $"{h.Gap:0.#####} mm" : T("допир", "contact");
            if (h.Volume > 0 && (!samples || h.Step == worst)) { hits.Add(h.A); hits.Add(h.B); }
            string where = samples ? "  @ " + AssemblyModel.Sample(Parts, at, h.Step)[at].Value.ToString("0.###") : "";
            var b = Tool(report, $"#{h.A + 1} × #{h.B + 1}   {info}{where}", () => { if (samples) { Remember(); Move(AssemblyModel.Sample(Parts, at, h.Step)[at].Value); Fit(); } hits.Clear(); hits.Add(h.A); hits.Add(h.B); RenderScene(); status.Text = Parts[h.A].Name + "  ×  " + Parts[h.B].Name + "     " + info + where; });
            b.ToolTip = Parts[h.A].Name + " / " + Parts[h.B].Name;
        }
        status.Text = (samples ? T("11 позиции", "11 samples") : T("Текуща позиция", "Current position")) + T("    ·    застъпвания ", "    ·    overlaps ") + result.Count(h => h.Volume > 0) + T("    ·    допири и хлабини до прага ", "    ·    contacts and gaps within threshold ") + result.Count(h => h.Volume == 0);
        RenderScene();
    }
    void ClearReport() { report.Children.Clear(); hits.Clear(); }
    void Remember() { undo.Push(Parts); redo.Clear(); }
    void History(Stack<Occurrence[]> from, Stack<Occurrence[]> to)
    {
        Stop(); if (from.Count == 0) return; to.Push(Parts); Parts = from.Pop(); at = Math.Min(at, Parts.Length - 1); Refresh(true);
    }
    void Change(Occurrence[] next, int index)
    {
        AssemblyModel.Matrices(next, Keys); Remember(); Parts = next; at = index; Refresh(true);
    }
    void Select(int index) { Apply(); at = index; Refresh(false); }
    void Apply()
    {
        Stop(); var p = draft(); if (p == P) return;
        var next = Parts.ToArray();
        for (int i = 0; i < next.Length; i++) if (next[i].Key == p.Key) next[i] = next[i] with { Name = p.Name };
        next[at] = p; Change(next, at);
    }
    void Remove()
    {
        Stop();
        if (Parts.Length == 1) { if (MessageBox.Show(this, T("Премахване на последния компонент?", "Remove the last component?"), "Contour CAD", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { Parts = []; DialogResult = true; } return; }
        int Remap(int i) => i == at ? -1 : i > at ? i - 1 : i;
        if (Parts.Any(p => p.Driver == at || p.Parent == at)) throw new InvalidDataException(T("Първо освободете зависимите връзки.", "Detach dependent joints first."));
        Change(Parts.Where((_, i) => i != at).Select(p => p with { Parent = Remap(p.Parent), Driver = Remap(p.Driver) }).ToArray(), 0);
    }
    void Stop() { mating = 0; timer.Stop(); play.Content = T("▶  Движение", "▶  Drive"); }
    void Toggle()
    {
        if (timer.IsEnabled) { Stop(); return; }
        Apply();
        if (!motion.IsEnabled) return;
        sign = P.Value >= P.High ? -1 : 1; Remember(); Fit(true); play.Content = T("Ⅱ  Пауза", "Ⅱ  Pause"); timer.Start();
    }
    void Move(double amount)
    {
        mating = 0;
        try
        {
            var next = Parts.ToArray(); next[at] = P with { Value = amount };
            AssemblyModel.Matrices(next, Keys);
            Parts = next; ClearReport(); UpdateMotion(); displayEdges.Navigate(true); RenderScene(); Hint();
        }
        catch (Exception e) { Stop(); UpdateMotion(); status.Text = e.Message; }
    }
    void UpdateMotion()
    {
        updating = true; motion.Minimum = P.Low; motion.Maximum = P.High; motion.Value = P.Value;
        motion.IsEnabled = play.IsEnabled = P.Joint >= 2 && P.Driver < 0;
        reading.Text = motion.IsEnabled ? $"{P.Value:0.##}" + (P.Joint is 3 or 5 ? " mm" : "°") : "—";
        value.Text = N(P.Value); updating = false;
    }
    void Hint() => status.Text = (explode ? T("Разглобен изглед   /   ", "Exploded view   /   ") : "") + T("Десен бутон · завъртане     Среден · преместване     Колело · мащаб     Ляв · избор", "Right drag · orbit     Middle drag · pan     Wheel · zoom     Left click · select");
    void Refresh(bool fit)
    {
        ClearReport(); Hint(); tree.Children.Clear(); tree.Margin = new Thickness(9);
        Heading(T("КОМПОНЕНТИ", "COMPONENTS") + "   /   " + Parts.Length, tree);
        for (int i = 0; i < Parts.Length; i++)
        {
            int index = i;
            var b = Tool(tree, $"{i + 1}    {Parts[i].Name}\n      {joints[Parts[i].Joint]}", () => Select(index), at == i);
            b.HorizontalContentAlignment = HorizontalAlignment.Left; b.ToolTip = Parts[i].Name;
        }
        Heading(T("ДОБАВЯНЕ", "INSERT"), tree);
        if (add.Parent is Panel old) old.Children.Remove(add);
        var row = new StackPanel { Orientation = Orientation.Horizontal }; tree.Children.Add(row); row.Children.Add(add);
        Tool(row, T("+ Нов", "+ Add"), () => { Apply(); string key = Keys[add.SelectedIndex]; Change([.. Parts, new(key, Parts.FirstOrDefault(p => p.Key == key)?.Name ?? add.Text)], Parts.Length); });
        Tool(tree, T("Копирай компонента", "Duplicate component"), () => { Apply(); Change([.. Parts, P with { X = P.X + 20 }], Parts.Length); });
        Tool(tree, Parts.Length == 1 ? T("Изчисти сглобката", "Clear assembly") : T("Премахни", "Remove"), Remove);
        Editor(); UpdateMotion(); BuildScene(); RenderScene(); if (fit) Fit();
    }
    void Editor()
    {
        options.Children.Clear();
        Heading(T("ДЕТАЙЛ", "PART") + "   /   #" + (at + 1) + "    ·    " + T("Тяло ", "Body ") + (Array.IndexOf(Keys, P.Key) + 1));
        var name = Field(P.Name);
        Heading(T("ВРЪЗКА   /   ОС", "JOINT   /   AXIS"));
        StackPanel Row() { var r = new StackPanel { Orientation = Orientation.Horizontal }; options.Children.Add(r); return r; }
        var line = Row(); var type = Choice(joints, P.Joint, line); type.Width = 162;
        var axis = Choice(["X", "Y", "Z"], P.Axis, line); axis.Width = 64;
        var labels = Parts.Select((p, i) => (i + 1) + "   " + p.Name).ToArray();
        var parent = Choice([T("Световна система", "World"), .. labels], P.Parent + 1);
        TextBox[] Numbers(string label, params double[] vals)
        {
            Heading(label); var row = Row(); return vals.Select(x => Field(N(x), row, 74)).ToArray();
        }
        var pos = Numbers(T("ОТМЕСТВАНЕ   X / Y / Z   mm", "OFFSET   X / Y / Z   mm"), P.X, P.Y, P.Z);
        var pivot = Numbers(T("ЦЕНТЪР   X / Y / Z   mm", "PIVOT   X / Y / Z   mm"), P.CX, P.CY, P.CZ);
        var range = Numbers(T("МИН.   /   МАКС.   /   СТОЙНОСТ", "MIN   /   MAX   /   VALUE"), P.Low, P.High, P.Value);
        value = range[2];
        var aux = Numbers(T("ДОПЪЛНИТЕЛНИ ОСИ   U / V", "EXTRA AXES   U / V"), P.U, P.V);
        var help = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 5, 3, 2), FontSize = 12 }; options.Children.Add(help);
        Heading(T("ЗАДВИЖВАНЕ   /   ОТНОШЕНИЕ", "DRIVER   /   RATIO"));
        var link = Row(); var driver = Choice([T("Независимо", "Independent"), .. labels], P.Driver + 1, link); driver.Width = 150;
        var ratio = Field(N(P.Ratio), link, 74);
        void Adapt()
        {
            int j = type.SelectedIndex; parent.IsEnabled = j != 0; axis.IsEnabled = j >= 2;
            foreach (var c in pivot) c.IsEnabled = j is 2 or 4 or 6;
            foreach (var c in range) c.IsEnabled = j >= 2;
            driver.IsEnabled = j >= 2; ratio.IsEnabled = j >= 2 && driver.SelectedIndex > 0;
            aux[0].IsEnabled = j >= 4; aux[1].IsEnabled = j == 6;
            help.Text = j switch
            {
                4 => T("Ъгъл в °, U е ходът по оста в mm.", "Angle in °, U is axial travel in mm."),
                5 => T("Ход в равнината, перпендикулярна на оста. При Z движението е по X, U е по Y.", "Travel normal to the axis. For Z, travel is X and U is Y."),
                6 => T("Три ъгъла в ° по осите в цикличен ред.", "Three angles in ° in cyclic axis order."),
                3 => T("Линеен ход в mm.", "Linear travel in mm."),
                2 => T("Завъртане около центъра в °.", "Rotation around pivot in °."),
                _ => T("Позицията се задава чрез отместване.", "Position is set by the offset.")
            };
        }
        type.SelectionChanged += (_, _) => Adapt(); driver.SelectionChanged += (_, _) => Adapt(); Adapt();
        draft = () => new(P.Key, name.Text.Trim(), type.SelectedIndex == 0 ? -1 : parent.SelectedIndex - 1, type.SelectedIndex, axis.SelectedIndex, Read(pos[0]), Read(pos[1]), Read(pos[2]), Read(pivot[0]), Read(pivot[1]), Read(pivot[2]), Read(range[0]), Read(range[1]), Read(range[2]), Read(aux[0]), Read(aux[1]), type.SelectedIndex < 2 ? -1 : driver.SelectedIndex - 1, Read(ratio));
        Tool(options, T("Обнови връзката", "Update joint"), Apply, true);
    }
    void BuildScene()
    {
        scene.Children.Clear(); models.Clear(); outlines.Clear(); displayEdges.Reset();
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(112, 114, 124)));
        group.Children.Add(new DirectionalLight(Colors.White, new(-.4, .6, -1)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(115, 130, 148), new(.6, -1, -.4)));
        double span = 0;
        foreach (var p in Parts)
        {
            if (!meshes.TryGetValue(p.Key, out var mesh)) mesh = meshes[p.Key] = app.bodies[Array.IndexOf(Keys, p.Key)].Mesh();
            span = Math.Max(span, mesh.Bounds.SizeZ + 5);
            var model = new GeometryModel3D { Geometry = mesh };
            group.Children.Add(model); models.Add(model);
            if (!edgeCache.TryGetValue(p.Key, out var edges))
            {
                var size = mesh.Bounds;
                double length = Math.Max(size.SizeX, Math.Max(size.SizeY, size.SizeZ));
                edges = edgeCache[p.Key] = app.EdgeModel(Array.IndexOf(Keys, p.Key), false, length * .68);
            }
            var overlay = edges == null ? null : new GeometryModel3D(edges.Geometry, edges.Material) { BackMaterial = edges.Material };
            outlines.Add(overlay); if (overlay != null) displayEdges.Group.Children.Add(overlay);
        }
        spread = explode ? span : 0;
        scene.Children.Add(new ModelVisual3D { Content = group }); displayEdges.Attach(scene);
    }
    void RenderScene()
    {
        var transforms = AssemblyModel.Matrices(Parts, Keys, spread);
        string[] palette = ["#8199AA", "#DB9550", "#5BB1AE", "#AC97C9", "#ABC077"];
        for (int i = 0; i < models.Count; i++)
        {
            var model = models[i];
            if (model.Transform.Value != transforms[i])
            {
                model.Transform = new MatrixTransform3D(transforms[i]);
                if (outlines[i] != null) outlines[i].Transform = model.Transform;
            }
            var tint = hits.Contains(i) ? "#DF4938" : at == i ? "#2288CE" : palette[Array.IndexOf(Keys, Parts[i].Key) % palette.Length];
            if (!partMaterials.TryGetValue(tint, out var mat))
            {
                mat = new MaterialGroup();
                mat.Children.Add(new DiffuseMaterial(Paint(tint)));
                mat.Children.Add(new SpecularMaterial(Paint("#536472"), 36));
                mat.Freeze(); partMaterials.Add(tint, mat);
            }
            if (model.Material != mat) model.Material = model.BackMaterial = mat;
        }
    }
    void View(double a, double e) { az = a; el = e; Fit(); }
    void Fit(bool sweep = false)
    {
        var box = Rect3D.Empty;
        foreach (var m in models) box.Union(m.Bounds);
        if (box.IsEmpty) return;
        if (sweep && motion.IsEnabled)
        {
            for (int step = 0; step <= 10; step++)
            {
                try
                {
                    var frames = AssemblyModel.Matrices(AssemblyModel.Sample(Parts, at, step), Keys, spread);
                    for (int i = 0; i < frames.Length; i++) box.Union(new MatrixTransform3D(frames[i]).TransformBounds(models[i].Geometry.Bounds));
                }
                catch (InvalidDataException) { /* A linked joint may reach its limit earlier. */ }
            }
        }
        center = new(box.X + box.SizeX / 2, box.Y + box.SizeY / 2, box.Z + box.SizeZ / 2);
        double diameter = new Vector3D(box.SizeX, box.SizeY, box.SizeZ).Length;
        camera.Width = diameter * 1.23 * Math.Max(1, scene.ActualWidth / Math.Max(1, scene.ActualHeight));
        distance = Math.Max(100, diameter * 5); CameraUpdate();
    }
    void CameraUpdate()
    {
        double a = az * Math.PI / 180, e = el * Math.PI / 180;
        var d = new Vector3D(Math.Cos(a) * Math.Cos(e), Math.Sin(a) * Math.Cos(e), Math.Sin(e));
        camera.LookDirection = -d; camera.Position = center + d * distance; camera.UpDirection = new(0, 0, 1);
        app.NavCube(d, cube, a, e, camera, (x, y) => View(x * 180 / Math.PI, y * 180 / Math.PI), (x,y) => { az = x * 180 / Math.PI; el = y * 180 / Math.PI; CameraUpdate(); });
    }
}
