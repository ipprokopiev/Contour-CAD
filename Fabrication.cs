using System.Text;
record StockCut(int Id, string Role, double Length, int Angle, int Bar, double Loss);
record MetalSpec
{
    public double T { get; init; } = 2;
    public double R { get; init; } = 2;
    public double K { get; init; } = .4;
    public double Width { get; init; } = 100;
    public double Relief { get; init; } = 3;
    public string BendAxis { get; init; } = "Y";
    public double[] Runs { get; init; } = [35, 100, 35];
    public double[] Angles { get; init; } = [90, 90];
    public double[][] Holes { get; init; } = [[17, 20, 10], [17, 80, 10], [161, 20, 10], [161, 80, 10], [89, 50, 24]];
    // Left, right, front, rear. Each pair is the straight length and signed angle.
    public double[][] LipAngles { get; init; } = [[90],[90],[90],[90]];
    public double[][] ExtraLips { get; init; } = [[],[],[],[]];
    public double[] Lips { get; init; } = new double[4];
    public double[][] Flanges { get; init; } = [];
    public double[][] Slots { get; init; } = [];
    public double[][] Polygons { get; init; } = [];
    public double[][] Marks { get; init; } = [];
    public double[][] Corners { get; init; } = [];
    public double[][] Windows { get; init; } = [];
    public double Density { get; init; } = 7.85;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsTray => Flanges.Length == 4;
    public static MetalSpec Tray => Blank with { Runs = [160], Width = 100, Relief = 1, Flanges = [[25, 90], [25, 90], [25, 90], [25, 90]] };
    public static MetalSpec Enclosure => Tray with
    {
        Holes = [[42, 42, 6], [177, 42, 6], [42, 117, 6], [177, 117, 6], [12, 51, 7], [12, 106, 7], [206, 51, 7], [206, 106, 7]],
        Slots = [.. Enumerable.Range(0, 7).Select(i => new double[] { 64 + i * 9, 79, 4, 43 }), [109, 12, 60, 8], [109, 146, 60, 8]],
        Windows = [[151, 79, 28, 32]]
    };
    public double[][] Table { get; init; } = [];
    public double X { get; init; } = 1000;
    public double Y { get; init; } = 600;
    public double Height { get; init; } = 760;
    public double Size { get; init; } = 40;
    public double Depth { get; init; } = 60;
    public int Profile { get; init; } = 0;
    [System.Text.Json.Serialization.JsonIgnore]
    public string LayoutKey => Axes.Length > 0 ? "A" + Axes.Length : $"F{Cross}-{Height > 0}-{Shelf > 0}-{Height > 0 && Weld > 0}";
    public double Stock { get; init; } = 6000;
    public double Kerf { get; init; } = 3;
    public double Weld { get; init; } = 4;
    public int Cross { get; init; } = 2;
    public double Shelf { get; init; } = 150;
    public bool Mitre { get; init; } = true;
    public double[][] Axes { get; init; } = [];
    public static MetalSpec Bracket => new() { Runs = [50, 45, 50], Angles = [90, -90], Relief = 0, Width = 75, Holes = [[20, 18, 8], [20, 57, 8], [134, 18, 8], [134, 57, 8]] };
    public static MetalSpec Blank => new() { Holes = [], Runs = [90], Angles = [], Relief = 0 };
    public static MetalSpec Hem => new() { Holes = [], Runs = [110, 22], Angles = [180], Relief = 0 };
    public Feature Make(bool frame) => new(frame ? "FrameMetal" : "SheetMetal", [], [], [], [], Metal: this);
}
partial class Studio
{
    void OpenMetal(bool frame, int index = -1)
    {
        if (busy) return;
        var op = frame ? "FrameMetal" : "SheetMetal";
        if (index < 0) index = Array.FindLastIndex(design.Steps, f => f.Op == op && !f.Suppressed);
        var win = new MetalWindow(this, frame, index) { Owner = this };
        if (win.ShowDialog() != true) return;
        var f = win.Spec.Make(frame);
        if (win.Append || index < 0)
        {
            var candidate = design with { Steps = [.. design.Steps, f] };
            Work(() => Build(candidate, doc, design.Steps.Length, bodies), b => Publish(b, op));
        }
        else
        {
            var steps = design.Steps.ToArray();
            if (frame && steps[index].Metal.LayoutKey != win.Spec.LayoutKey)
            {
                string prefix = index + ".";
                if (design.Parts.Any(p => p.Key.StartsWith(prefix)) || steps.Any(s => s.Inputs.Any(key => key.StartsWith(prefix)) || s.Sketch?.Base?.Owner?.StartsWith(prefix) == true) || doc.Base?.Owner?.StartsWith(prefix) == true)
                    throw new InvalidDataException(L("Има зависимости към профилите. Използвайте „Като нова операция“ при смяна на броя или вида им.", "Profiles have dependents. Use As new feature when changing member count or layout."));
            }
            steps[index] = f;
            Regenerate(design with { Steps = steps }, doc, false, op);
        }
    }
}
partial class MetalWindow : Workbench
{
    internal MetalSpec Spec;
    internal bool Append;
    readonly bool frame;
    readonly int index;
    readonly StackPanel summary = new() { Margin = new Thickness(11, 4, 11, 12) };
    readonly WrapPanel ribbon = new() { Margin = new Thickness(7, 3, 7, 3) };
    readonly Dictionary<string, TextBox> fields = new();
    readonly List<(TextBox len, TextBox angle)> bends = new();
    CheckBox miter;
    ComboBox profile;
    TextBox diameter;
    bool placing;
    string ProfileLabel() => Spec.Axes.Length > 0 && Spec.Profile == 2 ? "Ø" + Num(Spec.Size) : Num(Spec.Size) + " × " + Num(Spec.Axes.Length > 0 && Spec.Profile == 1 ? Spec.Depth : Spec.Size);
    StackPanel runs;
    bool flat;
    Result last;
    string TName(string role) => role switch
    {
        "Rail" => T("Надлъжен", "Rail"),
        "End" => T("Челен", "End"),
        "Brace" => T("Напречник", "Brace"),
        "Leg" => T("Крак", "Leg"),
        "ShelfX" => T("Рафт X", "Shelf X"),
        "ShelfY" => T("Рафт Y", "Shelf Y"),
        _ => T("Ос", "Axis")
    };
    string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    string Exact(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    internal MetalWindow(Studio studio, bool structural, int edit = -1) : base(studio, structural ? (studio.en ? "Frame" : "Рамка") : (studio.en ? "Sheet metal" : "Ламарина"))
    {
        frame = structural; index = edit;
        autoEdge = !frame && edit < 0;
        Spec = edit < 0 ? (frame ? new() : MetalSpec.Blank) : studio.design.Steps[edit].Metal;
        Tool(tools, T("Обнови модела", "Update model"), () => Run("view"));
        Tool(tools, edit < 0 ? T("✓  Създай", "✓  Create") : T("✓  Приложи", "✓  Apply"), () => Run("accept"), true);
        if (edit >= 0) Tool(tools, T("+ Като нова операция", "+ As new feature"), () => Run("add"));
        if (!frame) InitSheetHistory();
        Tool(tools, T("Отказ", "Cancel"), Close);
        Button IconButton(string icon, string caption, Action action)
        {
            var btn = Tool(ribbon, caption, action); btn.Background = PanelColor; btn.Foreground = TextColor; btn.Padding = new Thickness(6, 3, 6, 2);
            var col = new StackPanel(); var image = app.ToolIcon(icon, 26); col.Children.Add(image);
            col.Children.Add(new TextBlock { Text = caption, FontSize = 11.8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
            btn.Content = col; return btn;
        }
        void Icon(string icon, string caption, Action action) => IconButton(icon, caption, action);
        void Divider() => ribbon.Children.Add(new Border { Width = 1, Height = 46, Background = app.Line, Margin = new Thickness(7, 3, 7, 3) });
        if (!frame)
        {
            Icon("Rectangle", T("Лист", "Blank"), () => Preset(MetalSpec.Blank));
            IconButton("FaceSketch", T("От скица", "From sketch"), () => Preset(FromSketch(app.doc, ReadSpec()))).IsEnabled = app.doc.Items.Length > 0;
            Icon("Shell", T("Кутия", "Tray"), () => Preset(MetalSpec.Tray));
            Icon("Body", T("Корпус", "Enclosure"), () => Preset(MetalSpec.Enclosure));
            Icon("SheetMetal", T("U профил", "Channel"), () => Preset(new()));
            Icon("Chamfer", T("Z планка", "Z bracket"), () => Preset(MetalSpec.Bracket));
            Icon("Fillet", T("Подгъв", "Hem"), () => Preset(MetalSpec.Hem));
            Divider();
            flangeButton = IconButton("Extrude", T("Фланец", "Flange"), () => AddRun("25", "90"));
            hemButton = IconButton("Revolve", T("Подгъни", "Add hem"), () => AddRun("15", "180"));
            removeButton = IconButton("Delete", T("Премахни", "Remove"), RemoveRun);
            Icon("SheetMetal", T("Сгъни", "Refold"), () => { Run("view", false); });
            Icon("Sketch", T("Разгъвка", "Flat pattern"), () => { Run("view", true); });
            Icon("Export", "DXF  1:1", () => Run("dxf"));
        }
        else
        {
            Icon("Rectangle", T("Контур", "Perimeter"), () => Preset(new() { Height = 0, Shelf = 0, Cross = 0, Weld = 0 }));
            Icon("FrameMetal", T("Маса", "Workbench"), () => Preset(new()));
            Icon("Line", T("По оси", "By axes"), () => Preset(new() { Axes = [[0, 0, 0, 600, 0, 0], [0, 200, 0, 600, 200, 300]], Shelf = 0, Height = 0, Weld = 0 }));
            Divider();
            Icon("Select", T("Всички", "All"), () => Highlight(-1));
            Icon("Fit", T("Побери", "Fit"), () => { if (flat) DrawFlat(); else FitModel(); });
            Icon("Export", T("Разкрой CSV", "Cut list CSV"), () => Run("csv"));
        }
        Icon("Export", "STEP", () => Run("step"));
        if (!frame) Icon("Dim", T("Сгъвки CSV", "Bends CSV"), () => Run("csv"));
        Docked(new Border { Background = PanelColor, Child = ribbon, BorderBrush = app.Line, BorderThickness = new Thickness(0, 0, 0, 1) }, Dock.Top);
        if(!frame) InitSheetPalette();
        else Docked(new ScrollViewer { Content = summary, Width = 215, Background = PanelColor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Left);
        InitScene(); Inputs(Spec); Loaded += (_, _) => { if (!frame) Run("view",true); else Run("view"); };
    }
    void Preset(MetalSpec spec)
    {
        EndPlacement();
        autoEdge = !frame && (spec.IsTray || spec.Angles.Length == 0);
        Compute(Request(spec), res => { Remember(spec); Spec = spec; Inputs(spec); ShowResult(res, !frame && !spec.IsTray && spec.Angles.Length == 0); if (flat) PaletteState(0); });
    }
    void Mark() { EndPlacement(); status.Text = T("Променени настройки   ·   Натиснете „Обнови модела“ или Enter.", "Settings changed   ·   Select Update model or press Enter."); }
    StackPanel Row(Panel parent)
    {
        var r = new StackPanel { Orientation = Orientation.Horizontal }; parent.Children.Add(r); return r;
    }
    TextBox Input(string data, Panel panel, int size = 0)
    {
        var box = Field(data, panel, size); box.TextChanged += (_, _) => Mark();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && !box.AcceptsReturn) { Run("view"); e.Handled = true; } };
        return box;
    }
    void Inputs(MetalSpec m)
    {
        fields.Clear(); bends.Clear(); options.Children.Clear();
        void Pair(string label, string name, double value, string name2, double value2)
        {
            Heading(label); var row = Row(options); fields[name] = Input(Exact(value), row, 115); fields[name2] = Input(Exact(value2), row, 115);
        }
        void Multi(string key, string label, double[][] vals, int height)
        {
            Heading(label);
            var box = Input(string.Join("\n", vals.Select(row => string.Join("   ", row.Select(Exact)))), options);
            box.AcceptsReturn = true; box.MaxLength = 6000; box.FontFamily = new FontFamily("Consolas"); box.Height = height; box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; box.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            fields[key] = box;
        }
        Heading((index >= 0 ? "#" + (index + 1) + "   /   " : "") + T("ПАРАМЕТРИ   ·   mm", "PARAMETERS   ·   mm"));
        if (!frame)
        {
            Pair(T("Дебелина t   /   Радиус R", "Thickness t   /   Inside radius R"), "t", m.T, "r", m.R);
            Pair(T("Ширина   /   K-фактор", "Width   /   K-factor"), "w", m.Width, "k", m.K);
            Pair(T("Отстъп по край / ρ, g/cm³", "Edge relief / ρ, g/cm³"), "g", m.Relief, "density", m.Density);
            tray = m.IsTray;
            flangeButton.Visibility = hemButton.Visibility = removeButton.Visibility = tray ? Visibility.Collapsed : Visibility.Visible;
            BendFields(m);
            if (tray) TrayFields(m);
            else
            {
                Heading(T("№     Права, mm       Завой преди нея, °", "No.   Run, mm          Prior bend, °"));
                options.Children.Add(runs = new());
                for (int i = 0; i < m.Runs.Length; i++) AddRun(Exact(m.Runs[i]), i == 0 ? "" : Exact(m.Angles[i - 1]));
            }
            ShapeFields();
            Multi("holes", T("Отвори в разгъвката   X   Y   Ø", "Flat holes   X   Y   Ø"), m.Holes, 72);
            Multi("slots", T("Прорези   X   Y   Д×Ш (4 числа)", "Slots    X   Y   W   H"), m.Slots, 68);
            Multi("windows", T("Прозорци   X   Y   Д×Ш (4 числа)", "Windows    X   Y   W   H"), m.Windows, 58);
            Multi("table", T("Таблица   |ъгъл|    добавка, mm", "Table   |angle|    allowance, mm"), m.Table, 55);
            Note(options, T("Правите се мерят между допирателните. За огъване надолу използвайте отрицателен ъгъл. Празна таблица използва K.", "Runs are tangent to tangent. Use a negative bend to fold down. Blank table uses K."));
        }
        else
        {
            Pair(T("Дължина X   /   Ширина Y", "Length X   /   Width Y"), "x", m.X, "y", m.Y);
            Pair(T("Височина   /   Кота на рафт", "Height   /   Shelf elevation"), "h", m.Height, "s", m.Shelf);
            Pair(T("Страна или Ø   /   Стена (0 = плътен)", "Size or Ø   /   Wall (0 = solid)"), "a", m.Size, "t", m.T);
            Pair(T("Напречници   /   Катет на шев", "Crossbars   /   Weld leg"), "n", m.Cross, "b", m.Weld);
            miter = new() { IsChecked = m.Mitre, Content = T("Срезове на рамката под 45°", "45° perimeter mitres"), Foreground = TextColor, Margin = new Thickness(3, 10, 3, 4) };
            options.Children.Add(miter); miter.Click += (_, _) => Mark();
            Pair(T("Дължина на прът   /   Срез", "Stock length   /   Kerf"), "stock", m.Stock, "kerf", m.Kerf);
            Multi("axes", T("Оси    X₁ Y₁ Z₁    X₂ Y₂ Z₂", "Axes    X₁ Y₁ Z₁    X₂ Y₂ Z₂"), m.Axes, 100);
            Heading(T("Сечение само за оси   /   Височина", "Axes only  ·  Section   /   Depth"));
            var section = Row(options); profile = Choice([T("Квадрат", "Square"), T("Правоъгълник", "Rectangle"), T("Кръг", "Round")], m.Profile, section); profile.Width = 148;
            fields["depth"] = Input(Exact(m.Depth), section, 80); fields["depth"].IsEnabled = m.Profile == 1;
            profile.SelectionChanged += (_, _) => { fields["depth"].IsEnabled = profile.SelectedIndex == 1; Mark(); };
            Note(options, T("Попълнени оси заменят рамката с отделни профили с прави краища. За плоска рамка задайте височина и рафт 0. Котата е до долния ръб на рафта.", "Axes replace the frame with individual square-ended members. For a flat frame set height and shelf to 0. Shelf elevation is its bottom edge."));
        }
        Tool(options, T("Обнови модела", "Update model"), () => Run("view"), true);
    }
    void AddRun(string length, string angle)
    {
        if (bends.Count >= 21) throw new InvalidDataException(T("До 20 сгъвки.", "Up to 20 bends."));
        var row = Row(runs);
        row.Children.Add(new TextBlock { Text = (bends.Count + 1).ToString(), Width = 29, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) });
        var l = Input(length, row, 99); var a = Input(angle, row, 96); a.IsEnabled = bends.Count > 0;
        bends.Add((l, a)); Mark();
    }
    void RemoveRun() { if (bends.Count > 1) { runs.Children.RemoveAt(bends.Count - 1); bends.RemoveAt(bends.Count - 1); Mark(); } }
    void Note(Panel panel, string message)
    {
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 5, 3, 6), Foreground = TextColor, FontSize = 12.4 });
    }
    internal MetalSpec ReadSpec()
    {
        double Read(string text)
        {
            if (!double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || Math.Abs(v) > 1e6)
                throw new InvalidDataException(T("Проверете числото ", "Check the number ") + text);
            return v;
        }
        double D(string name) => Read(fields[name].Text);
        double[][] Rows(string name, int size)
        {
            var rows = fields[name].Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line => line.Split([' ', '\t', ';'], StringSplitOptions.RemoveEmptyEntries).Select(Read).ToArray()).ToArray();
            if (rows.Any(r => r.Length != size)) throw new InvalidDataException(T("Стойности на ред, разделени с интервал — ", "Space-separated values per line — ") + size);
            return rows;
        }
        if (!frame)
        {
            if (D("density") <= 0 || D("density") > 30) throw new InvalidDataException(T("Проверете плътността.", "Check density."));
            return new()
            {
                T = D("t"),
                R = D("r"),
                BendAxis = tray ? "Y" : Spec.BendAxis,
                Width = D("w"),
                Relief = D("g"),
                K = D("k"),
                Density = D("density"),
                Runs = tray ? [D("base")] : bends.Select(x => Read(x.len.Text)).ToArray(),
                Angles = tray ? [] : bends.Skip(1).Select(x => Read(x.angle.Text)).ToArray(),
                ExtraLips = tray ? Enumerable.Range(0,4).Select(i=>ReadReturns(i,false)).ToArray() : [[],[],[],[]],
                LipAngles = tray ? Enumerable.Range(0,4).Select(i=>ReadReturns(i,true)).ToArray() : [[90],[90],[90],[90]],
                Lips = tray ? Enumerable.Range(0,4).Select(i=>D("lip"+i)).ToArray() : new double[4],
                Flanges = tray ? Enumerable.Range(0, 4).Select(i => new[] { D("f" + i), D("a" + i) }).ToArray() : [],
                Table = Rows("table", 2),
                Holes = Rows("holes", 3),
                Slots = Rows("slots", 4),
                Polygons = Spec.Polygons, Marks = Spec.Marks, Corners = Spec.Corners,
                Windows = Rows("windows", 4)
            };
        }
        var n = D("n"); if (n != (int)n || n < 0 || n > 30) throw new InvalidDataException(T("Брой 0 … 30", "Count 0 … 30"));
        return new() { X = D("x"), Y = D("y"), Height = D("h"), Shelf = D("s"), Size = D("a"), Depth = D("depth"), Profile = profile.SelectedIndex, T = D("t"), Cross = (int)n, Weld = D("b"), Stock = D("stock"), Kerf = D("kerf"), Mitre = miter.IsChecked == true, Axes = Rows("axes", 6) };
    }
    internal object Request(MetalSpec spec) => new { op = frame ? "FrameMetal" : "SheetMetal", spec, preview = true };
    void Run(string mode, bool? nextFlat = null)
    {
        if (running) return;
        try
        {
            EndPlacement(); var data = ReadSpec();
            Compute(Request(data), r =>
            {
                Remember(data); Spec = data; ShowResult(r, nextFlat ?? flat);
                if (mode == "offset") Dispatcher.InvokeAsync(ApplyBend);
                if (mode == "bend") ArmBend();
                if (mode == "holes") BeginPlacement();
                if (mode is "accept" or "add") { Append = mode == "add"; DialogResult = true; return; }
                if (mode == "csv") Save("csv", frame ? "Stock" : "Bends", Csv());
                if (mode == "dxf") Save("dxf", "Flat", Convert.FromBase64String(r.Dxf));
                if (mode == "step") ComputeStep(r);
            });
        }
        catch (Exception e) { Error(e); }
    }
    void ComputeStep(Result r)
    {
        var name = frame ? "Frame" : flat ? "Flat" : "Folded";
        var data = flat ? new[] { r.Flat.Data } : r.Bodies.Select(x => x.Data).ToArray();
        Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) Compute(new { op = "STEP", data }, res => Save("step", name, Convert.FromBase64String(res.File))); }));
    }
    internal byte[] Csv()
    {
        var output = new StringBuilder("\uFEFF");
        if (frame)
        {
            output.AppendLine(T("Прът;Детайл;Вид;Профил mm;Стена mm;Дължина mm;Начало °;Край °;Срез mm;Остатък mm", "Bar;Part;Role;Section mm;Wall mm;Length mm;Start °;End °;Kerf mm;Offcut mm"));
            foreach (var group in last.Cuts.OrderBy(c => c.Bar).ThenByDescending(c => c.Length).GroupBy(c => c.Bar))
            {
                foreach (var c in group) output.AppendLine($"{c.Bar};{c.Id};{TName(c.Role)};{ProfileLabel()};{Num(Spec.T)};{Num(c.Length)};{c.Angle};{c.Angle};{Num(c.Loss)};");
                output.AppendLine($"{group.Key};;;;;;;;;{Num(last.Free[group.Key - 1])}");
            }
        }
        else
        {
            if (Spec.IsTray)
            {
                output.AppendLine(T("№;X1 mm;Y1 mm;X2 mm;Y2 mm;Ъгъл °;Добавка mm;Дебелина mm;Радиус mm", "No;X1 mm;Y1 mm;X2 mm;Y2 mm;Bend °;Allowance mm;Thickness mm;Radius mm"));
                for (int i = 0; i < last.Bends.Length; i++)
                {
                    var a = last.Bends[i]; double[] ends = Horizontal(a) ? [a[1], a[0], a[2], a[0]] : [a[0], a[1], a[0], a[2]];
                    output.AppendLine((i + 1) + ";" + string.Join(";", ends.Concat([a[3], a[4], Spec.T, Spec.R]).Select(Num)));
                }
                return Encoding.UTF8.GetBytes(output.ToString());
            }
            output.AppendLine(T("№;Ос X mm;От Y mm;До Y mm;Ъгъл °;Добавка mm;Дебелина mm;Радиус mm;Дължина mm;Ширина mm", "No;Axis X mm;From Y mm;To Y mm;Bend °;Allowance mm;Thickness mm;Radius mm;Length mm;Width mm"));
            for (int i = 0; i < last.Bends.Length; i++) output.AppendLine((i + 1) + ";" + string.Join(";", last.Bends[i].Concat([Spec.T, Spec.R, last.Length, Spec.Width]).Select(Num)));
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}
