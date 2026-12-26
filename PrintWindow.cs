using Microsoft.Win32;
using System.Diagnostics;
using System.Text;
partial class PrintWindow : Workbench
{
    internal PrintJob Saved;
    internal Body[] Converted;
    PrintPlan plan;
    int at;
    bool filling, dirty;
    readonly Stack<(PrintJob job, int index)> past = new(), future = new();
    readonly StackPanel objectList = new(), checks = new(), props = new();
    readonly Dictionary<string, TextBox> fields = [];
    readonly ComboBox profiles, units, colors, source;
    readonly TextBox title, cell;
    readonly Button send, convert, undo, redo, accept;
    readonly List<Button> exports = [];
    readonly TextBlock badge = new() { Padding = new Thickness(9, 7, 9, 7), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly string[] palette;
    readonly string initial;
    bool Selected => plan != null && at >= 0 && at < plan.Parts.Count;
    Placed Current => plan.Parts[at];
    static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
    static string Short(double x) => x.ToString("0.###", CultureInfo.InvariantCulture);
    static double Num(TextBox t)
    {
        if (!double.TryParse(t.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v)) throw new InvalidDataException("Проверете числото / Check number");
        return v;
    }
    StackPanel Row(Panel p) { var row = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(row); return row; }
    void Info(Panel p, string msg, Brush ink = null)
    {
        p.Children.Add(new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 3, 2, 3), FontSize = 12.4, Foreground = ink ?? TextColor });
    }
    void Numbers(Panel p, string label, params string[] names)
    {
        Heading(label, p); var row = Row(p);
        foreach (var name in names) { var f = Field("", row, names.Length == 2 ? 112 : 73); fields[name] = f; f.TextChanged += (_, _) => Mark(); f.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Update(); e.Handled = true; } }; }
    }
    public PrintWindow(Studio studio, string path = null) : base(studio, studio.en ? "3D print" : "3D печат")
    {
        initial = path; filling = true;
        Tool(tools, T("Обнови", "Update"), Update, true);
        accept = Tool(tools, T("Приложи", "Apply"), () => { if (dirty) { Update(true); return; } Saved = plan.Job; DialogResult = true; });
        undo = Tool(tools, "↶", () => History(past, future)); redo = Tool(tools, "↷", () => History(future, past));
        foreach (var (label, kind) in new[] { ("↓ 3MF", "3mf"), ("↓ STL", "stl"), ("↓ ASCII STL", "ascii"), ("↓ OBJ", "obj") })
            exports.Add(Tool(tools, label, () => Export(kind)));
        send = Tool(tools, T("Към слайсер", "Open slicer"), () => Export("3mf", true), true);
        Tool(tools, T("Отказ", "Cancel"), Close);
        var ribbon = new WrapPanel { Background = PanelColor, Margin = new Thickness(0, 0, 0, 1) };
        Docked(ribbon, Dock.Top);
        void Icon(string icon, string caption, Action action)
        {
            var b = Tool(ribbon, caption, action); b.Background = PanelColor; b.Foreground = TextColor; b.Padding = new Thickness(7, 3, 7, 2);
            var col = new StackPanel(); col.Children.Add(app.ToolIcon(icon, 26)); col.Children.Add(new TextBlock { Text = caption, FontSize = 11.6, Margin = new Thickness(0, 3, 0, 0) }); b.Content = col;
        }
        Icon("Import", T("Внос", "Import"), () => Import());
        Icon("Print", T("Нова платформа", "New plate"), () => Run(new PrintJob([]), 0));
        Icon("Body", T("Копие", "Duplicate"), () => Change(j => j with { Items = [.. j.Items, j.Items[at] with { ShiftX = 0, ShiftY = 0 }] }, plan?.Parts.Count ?? 0));
        Icon("Delete", T("Премахни", "Remove"), () => Change(j => j with { Items = j.Items.Where((_, i) => i != at).ToArray() }, Math.Max(0, at - 1)));
        Icon("Revolve", T("Ориентирай", "Orient"), () => Orient());
        Icon("Rectangular", T("Подреди", "Arrange"), () => Change(j => j with { Items = j.Items.Select(p => p with { ShiftX = 0, ShiftY = 0 }).OrderByDescending(p => p.Rotated(p.Source(app.design, app.bodies)).Points().Max(v => v.Y) - p.Rotated(p.Source(app.design, app.bodies)).Points().Min(v => v.Y)).ToArray() }, 0));
        Icon("Sketch", T("Поправка", "Repair"), () => Preview(false));
        Icon("Fillet", T("Опрости", "Simplify"), () => Preview(true));
        Icon("Fit", T("Побери", "Fit"), () => Fit(false));
        var left = new StackPanel { Margin = new Thickness(10, 4, 10, 10) };
        Docked(new ScrollViewer { Content = left, Width = 219, Background = PanelColor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Left);
        Heading(T("ОБЕКТИ", "OBJECTS"), left);
        left.Children.Add(new ScrollViewer { Content = objectList, MaxHeight = 152, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        if (app.bodies.Length > 0)
        {
            var row = Row(left);
            source = Choice(app.design.Keys.Select((k, i) => T("Тяло ", "Body ") + (i + 1)).ToArray(), Math.Max(0, app.active), row); source.Width = 94;
            Tool(row, T("+ Добави", "+ Add"), AddBody);
            Tool(left, T("Всички тела", "All bodies"), () => Run(new PrintJob(app.design.Keys.Select((k, i) => BodyPart(i)).ToArray()), 0));
        }
        Heading(T("ПРОВЕРКА НА МРЕЖАТА", "MESH CHECK"), left);
        left.Children.Add(badge); left.Children.Add(checks);
        convert = Tool(left, T("Създай CAD тяло", "Convert to solid"), ToSolid);
        Heading(T("ВХОДНИ ЕДИНИЦИ   /   STL · OBJ", "INPUT UNITS   /   STL · OBJ"), left);
        units = Choice(["mm", "cm", "m", "in"], 0, left);
        Heading(T("ПЛАТФОРМА   /   mm", "BUILD PLATE   /   mm"));
        profiles = Choice([T("По избор", "Custom"), "180 × 180 × 180", "220 × 220 × 250", "256 × 256 × 256", "300 × 300 × 300", "350 × 350 × 350"]);
        Numbers(options, "X                         Y                         Z", "X", "Y", "Z");
        Numbers(options, T("Отстояние   /   Мин. стена", "Gap   /   Min. wall"), "Gap", "Wall");
        Numbers(options, T("Надвес °   /   Опростяване mm", "Overhang °   /   Simplify mm"), "Angle", "Cell");
        cell = fields["Cell"]; cell.Text = "0.5";
        foreach (string axis in new[] { "X", "Y", "Z" }) fields[axis].TextChanged += (_, _) => { if (!filling) profiles.SelectedIndex = 0; };
        profiles.SelectionChanged += (_, _) =>
        {
            if (filling || profiles.SelectedIndex <= 0) return;
            filling = true; int size = new[] { 0, 180, 220, 256, 300, 350 }[profiles.SelectedIndex];
            fields["X"].Text = fields["Y"].Text = N(size); fields["Z"].Text = N(size == 220 ? 250 : size); filling = false; Mark();
        };
        options.Children.Add(props);
        Heading(T("ИЗБРАН ОБЕКТ", "SELECTED OBJECT"), props); title = Field("", props); title.TextChanged += (_, _) => Mark();
        palette = studio.en ? ["Ocean", "Gold", "Jade", "Indigo", "Ivory", "Silver"] : ["Синьо", "Златисто", "Зелено", "Индиго", "Слонова кост", "Сребристо"];
        colors = Choice(palette, 0, props); colors.SelectionChanged += (_, _) => Mark();
        Numbers(props, T("Завъртане   X / Y / Z   °", "Rotation   X / Y / Z   °"), "RX", "RY", "RZ");
        var turn = Row(props);
        foreach (var key in new[] { "RX", "RY", "RZ" }) Tool(turn, key[1] + " +90°", () => { fields[key].Text = N((Num(fields[key]) + 90) % 360); Update(); });
        Numbers(props, T("Отместване   X / Y   mm", "Offset   X / Y   mm"), "DX", "DY");
        Heading(T("Мащаб   %", "Scale   %"), props); fields["Scale"] = Field("100", props); fields["Scale"].TextChanged += (_, _) => Mark();
        Tool(options, T("Обнови и провери", "Update & inspect"), () => Update(), true);
        Info(options, T("Оранжево · надвес   Виолетово · тънка стена   Червено · грешка", "Orange · overhang   Violet · thin wall   Red · defect"));
        InitScene(); filling = false; Loaded += (_, _) => LoadInitial();
    }
    PrintPart BodyPart(int i) => new(T("Тяло ", "Body ") + (i + 1), app.design.Keys[i], Color: i % 6);
    void LoadInitial()
    {
        if (initial != null) { Import(initial); return; }
        var job = app.design.Print ?? new PrintJob(app.bodies.Length == 0 ? [] : [BodyPart(Math.Max(app.active, 0))]);
        Run(job, 0, false);
    }
    void Mark()
    {
        if (filling) return; dirty = true; Buttons(); status.Text = T("Промени без проверка · Натиснете „Обнови“.", "Changes pending · Select Update.");
    }
    void Buttons()
    {
        bool export = plan?.CanExport == true && !dirty;
        foreach (var b in exports) b.IsEnabled = export;
        send.IsEnabled = export; accept.IsEnabled = plan != null; undo.IsEnabled = past.Count > 0; redo.IsEnabled = future.Count > 0;
        convert.IsEnabled = Selected && !dirty && Current.Check.Printable && Current.Check.Shells == 1 && Current.Check.Mesh.Count <= 3000;
    }
    void Import(string path = null)
    {
        if (path == null)
        {
            var d = new OpenFileDialog { Filter = "STL · OBJ · 3MF|*.stl;*.obj;*.3mf" }; if (d.ShowDialog(this) != true) return; path = d.FileName;
        }
        var input = plan == null ? new PrintJob([]) : Read();
        var factor = new[] { 1d, 10, 1000, 25.4 }[units.SelectedIndex];
        Run(input, input.Items.Length, plan != null, false, () => input with { Items = [.. input.Items, .. MeshIO.Read(path, factor).Select(f => new PrintPart(f.Name, "", f.Mesh, f.Color))] });
    }
    void AddBody()
    {
        var j = Read(); Run(j with { Items = [.. j.Items, BodyPart(source.SelectedIndex)] }, j.Items.Length);
    }
    internal PrintJob Read()
    {
        double D(string s) => Num(fields[s]);
        var job = plan.Job; var items = job.Items.ToArray();
        if (Selected) items[at] = items[at] with { Name = title.Text.Trim(), Color = colors.SelectedIndex, RX = D("RX"), RY = D("RY"), RZ = D("RZ"), Percent = D("Scale"), ShiftX = D("DX"), ShiftY = D("DY") };
        return new(items, D("X"), D("Y"), D("Z"), D("Gap"), D("Wall"), D("Angle"));
    }
    void Update() => Update(false);
    void Update(bool apply)
    {
        if (running || plan == null) return;
        try { Run(Read(), at, true, apply); } catch (Exception e) { Error(e); }
    }
    void Change(Func<PrintJob, PrintJob> change, int next)
    {
        if (!Selected) return; var job = Read(); job.Validate(); Run(job, next, true, false, () => change(job));
    }
    void Orient() => Change(j => { var items = j.Items.ToArray(); items[at] = items[at].Orient(items[at].Source(app.design, app.bodies), j.Angle); return j with { Items = items }; }, at);
    void Preview(bool reduce)
    {
        if (!Selected) return;
        var job = Read(); var part = job.Items[at]; var size = Num(cell);
        Run(job, at, true, false, () =>
        {
            var original = part.Source(app.design, app.bodies);
            var before = new MeshCheck(original); var candidate = reduce ? before.Reduce(size * 100 / part.Percent) : before.Repair();
            if (reduce && candidate.Count >= original.Count) throw new InvalidDataException(T("Няма намаление. Увеличете стъпката.", "No reduction. Increase grid size."));
            var items = job.Items.ToArray(); items[at] = part with { Local = candidate, Key = "" }; return job with { Items = items };
        }, preview: true);
    }
    void History(Stack<(PrintJob job, int index)> from, Stack<(PrintJob job, int index)> to)
    {
        if (!from.TryPeek(out var s)) return;
        Run(s.job, s.index, false, false, null, () => { to.Push((plan.Job, at)); from.Pop(); });
    }
    async void Run(PrintJob job, int index, bool remember = true, bool apply = false, Func<PrintJob> build = null, Action success = null, bool preview = false)
    {
        if (running) return;
        running = true; root.IsEnabled = false; Cursor = Cursors.Wait;
        status.Text = T("Проверка на мрежите…", "Inspecting meshes…");
        try
        {
            var next = await Task.Run(() => new PrintPlan(build == null ? job : build(), app.design, app.bodies));
            if (preview)
            {
                var old = Current.Check; var candidate = next.Parts[index].Check;
                if (old.Printable && !candidate.Printable) throw new InvalidDataException(T("Опростяването уврежда мрежата. Намалете стъпката.", "Simplification introduces defects. Reduce grid size."));
                var previous = plan; var selected = at;
                Display(next, index);
                string msg = T("Преглед на промяната", "Preview change") + $"\n{old.Mesh.Count} → {candidate.Mesh.Count} " + T("триъгълника", "triangles") + $"\n{old.Open.Count} → {candidate.Open.Count} " + T("отворени ръба", "open edges") + $"\n{Short(old.Volume)} → {Short(candidate.Volume)} mm³\n" + T("Запазване като отделна мрежа на платформата?", "Keep as a separate mesh on the plate?");
                Cursor = null;
                if (MessageBox.Show(this, msg, "Contour CAD", MessageBoxButton.YesNo) == MessageBoxResult.No) { Display(previous, selected); return; }
                past.Push((previous.Job, selected)); future.Clear(); Buttons(); return;
            }
            success?.Invoke();
            if (remember && plan != null) { past.Push((plan.Job, at)); future.Clear(); }
            Display(next, index);
            if (apply) { Saved = next.Job; running = false; DialogResult = true; }
        }
        catch (Exception e)
        {
            if (plan == null) Display(new PrintPlan(new PrintJob([]), app.design, app.bodies), 0);
            status.Text = e.Message; Error(e);
        }
        finally { running = false; root.IsEnabled = true; Cursor = null; }
    }
    internal void Display(PrintPlan data, int selected)
    {
        plan = data; at = Math.Clamp(selected, 0, Math.Max(0, data.Parts.Count - 1)); dirty = false; filling = true;
        var j = data.Job;
        void Set(string key, double v) => fields[key].Text = N(v);
        Set("X", j.X); Set("Y", j.Y); Set("Z", j.Z); Set("Gap", j.Gap); Set("Wall", j.Wall); Set("Angle", j.Angle);
        profiles.SelectedIndex = Array.IndexOf(new[] { (0d, 0d, 0d), (180d, 180d, 180d), (220d, 220d, 250d), (256d, 256d, 256d), (300d, 300d, 300d), (350d, 350d, 350d) }, (j.X, j.Y, j.Z)) is int k && k >= 0 ? k : 0;
        props.Visibility = Selected ? Visibility.Visible : Visibility.Collapsed;
        objectList.Children.Clear(); checks.Children.Clear();
        for (int i = 0; i < j.Items.Length; i++)
        {
            int id = i; var item = j.Items[i];
            var b = Tool(objectList, $"{i + 1}   {item.Name}", () => Pick(id), i == at); b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.BorderThickness = new Thickness(5, 0, 0, 0); b.BorderBrush = Paint(MeshIO.Colors[item.Color]); b.ToolTip = item.Name;
        }
        badge.Background = Paint(data.CanExport ? "#D6F1E5" : Selected ? "#FFE2D9" : "#E3EDF4"); badge.Foreground = Paint(data.CanExport ? "#08644F" : "#773B2C");
        badge.Text = data.CanExport ? T("✓  Затворени мрежи", "✓  Closed meshes") : !Selected ? T("Добавете модел", "Add a model") : T("!  Проверете обектите", "!  Inspect objects");
        if (Selected)
        {
            var p = Current.Part; var c = Current.Check; var b = c.Bounds;
            title.Text = p.Name; colors.SelectedIndex = p.Color; Set("RX", p.RX); Set("RY", p.RY); Set("RZ", p.RZ); Set("Scale", p.Percent); Set("DX", p.ShiftX); Set("DY", p.ShiftY);
            Heading(Short(b.SizeX) + " × " + Short(b.SizeY) + " × " + Short(b.SizeZ) + " mm", checks);
            Info(checks, $"{c.Mesh.Count:N0} " + T("триъгълника", "triangles") + "   ·   " + (c.Printable ? Short(c.Volume / 1000) + " cm³" : "—"));
            Info(checks, T("Отворени ръбове", "Open edges") + "   " + c.Open.Count + "\n" + T("Невалидни връзки", "Non-manifold") + "   " + c.NonManifold + "\n" + T("Обърнати", "Reversed") + "   " + c.Reversed + "\n" + T("Пресичания", "Intersections") + "   " + c.Intersections + "\n" + T("Дублирани / нулеви", "Duplicates / zero") + "   " + c.Duplicate + " / " + c.Degenerate);
            Info(checks, T("Надвеси", "Overhangs") + "   " + Short(c.Unsupported) + " mm²\n" + T("Мин. стена ≈ ", "Min. wall ≈ ") + (double.IsInfinity(c.MinWall) ? "—" : Short(c.MinWall) + " mm"));
            if (c.Thin.Count > 0) Info(checks, T("Тънки участъци", "Thin spots") + "   " + c.Thin.Count, Paint("#B374D5"));
            if (data.Outside.Count > 0) Info(checks, T("Извън платформата", "Outside plate") + "   " + string.Join(", ", data.Outside.Select(i => i + 1)));
            if (data.Clash.Count > 0) Info(checks, T("Застъпване / разстояние", "Overlap / spacing") + "   " + string.Join(", ", data.Clash.Select(i => i + 1)));
        }
        filling = false; Buttons(); RenderScene();
        status.Text = T("Обекти", "Objects") + $"   {j.Items.Length}    /    {j.X} × {j.Y} × {j.Z} mm     ·     " + T("Ляв клик · избор     Десен · завъртане     Колело · мащаб", "Left · select     Right drag · orbit     Wheel · zoom");
    }
    void Pick(int index) { if (index == at || running) return; if (dirty) Run(Read(), index); else Display(plan, index); }
    void ToSolid()
    {
        if (!Selected || dirty) return;
        Compute(PrintPlan.ToSolid(Current.Check), r => { Converted = r.Bodies; DialogResult = true; });
    }
    void Export(string kind, bool slicer = false)
    {
        if (dirty || plan?.CanExport != true) return;
        string ext = kind == "ascii" ? "stl" : kind;
        var save = new SaveFileDialog { FileName = "Contour-Plate", Filter = ext.ToUpperInvariant() + " · mm|*." + ext, DefaultExt = "." + ext };
        if (save.ShowDialog(this) != true) return;
        Kernel.Atomic(save.FileName, plan.Encode(kind)); status.Text = save.FileName;
        if (!slicer) return;
        var choose = new OpenFileDialog { Title = T("Изберете локален слайсер", "Choose local slicer"), Filter = "Slicer|*.exe", FileName = "bambu-studio.exe", InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bambu Studio") };
        if (choose.ShowDialog(this) != true) return;
        var start = new ProcessStartInfo(choose.FileName) { UseShellExecute = false }; start.ArgumentList.Add(save.FileName); Process.Start(start);
    }
}



