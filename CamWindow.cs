using System.Text;
using System.Windows.Threading;

partial class Studio
{
    void OpenCam()
    {
        if (busy) return;
        var d = new CamWindow(this) { Owner = this };
        if (d.ShowDialog() != true) return;
        past.Push(Current); future.Clear(); design = design with { Cam = d.Saved }; operation = "CAM"; Refresh();
    }
}

partial class CamWindow : Workbench
{
    internal CamJob Saved;
    MillPlan plan;
    readonly StackPanel left = new() { Margin = new Thickness(9, 3, 9, 10) }, list = new(), details = new(), settings = new(), problems = new();
    readonly Dictionary<string, TextBox> fields = [];
    readonly Dictionary<string, StackPanel> pages = [];
    readonly List<CutOp> ops = [];
    readonly ComboBox source, origin, section, kind;
    readonly TextBox fixtures, material;
    readonly TextBlock quality = new() { TextWrapping = TextWrapping.Wrap, Padding = new Thickness(8), FontWeight = FontWeights.SemiBold };
    readonly Button nc, setup, review, play;
    readonly Slider playhead = new() { Minimum = 0, Width = 210, VerticalAlignment = VerticalAlignment.Center, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(6, 0, 6, 0) };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(70) };
    readonly TextBlock progress = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 75 };
    readonly TextBox code = new() { IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 13, Background = Paint("#132536"), Foreground = Paint("#9AE2C9"), Padding = new Thickness(13), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    int at;
    bool filling = true;
    double elapsed;
    static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    string OpName(Milling value) => value switch
    {
        Milling.Pocket => T("Джоб", "Pocket"),
        Milling.RoundPocket => T("Кръгъл джоб", "Circular pocket"),
        Milling.Face => T("Челосване", "Facing"),
        Milling.Outer => T("Външен контур", "Outer profile"),
        Milling.RoundOuter => T("Външна окръжност", "Round profile"),
        Milling.Inner => T("Вътрешен контур", "Inside profile"),
        _ => T("Отвор Ø на фрезата", "Plunge hole")
    };
    string Reason(string id) => id switch
    {
        "resolution" => T("Мрежата е груба за този Ø", "Grid too coarse for tool"),
        "empty" => T("Без отнет материал", "No stock removed"),
        "axis" => T("Извън хода на осите", "Travel exceeded"),
        "clamp" => T("Фреза в скоба", "Cutter hits fixture"),
        "holder" => T("Държач в скоба", "Holder hits fixture"),
        "speed" => T("Подаване или обороти над лимита", "Feed or RPM limit"),
        "stock" => T("Малка заготовка", "Undersized stock"),
        "reach" => T("Недостатъчна дължина на инструмента", "Insufficient reach"),
        "gouge" => T("Подрязване на модела", "Target gouge"),
        "rapid" => T("Нисък бърз ход", "Rapid below clearance"),
        _ => id
    };
    StackPanel Row(Panel p) { var row = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(row); return row; }
    void Info(Panel p, string msg) => p.Children.Add(new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 5, 3, 5), FontSize = 12, Foreground = TextColor });
    StackPanel Page(string name)
    {
        var page = new StackPanel(); pages[name] = page; settings.Children.Add(page); return page;
    }
    void ShowTab()
    {
        int k = 0; foreach (var p in pages.Values) p.Visibility = k++ == section.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }
    void Pair(Panel p, string title, string key, double a, string key2, double b, int width = 111)
    {
        Heading(title, p); var row = Row(p);
        fields[key] = Field(N(a), row, width); fields[key2] = Field(N(b), row, width);
    }
    public CamWindow(Studio studio) : base(studio, studio.en ? "Manufacture  /  CAM" : "Производство  /  CAM")
    {
        var j = app.design.Cam ?? (app.active >= 0 && app.active < app.bodies.Length ? CamJob.ForBody(app.bodies[app.active], app.design.Keys[app.active]) : new CamJob());
        if (j.Ops == null || j.Ops.Length < 1 || j.Ops.Length > 100 || j.Clamps == null || j.Processor != CamJob.Post) throw new InvalidDataException(T("Непозната CAM настройка.", "Unknown CAM setup."));
        ops.AddRange(j.Ops);
        Tool(tools, T("Изчисли", "Calculate"), Calculate, true);
        Tool(tools, T("Приложи", "Apply"), () => { Saved = Read(); DialogResult = true; });
        review = Tool(tools, T("Преглед NC", "NC preview"), () => { Stop(); code.Text = plan.Program(Read()); code.Visibility = code.IsVisible ? Visibility.Collapsed : Visibility.Visible; });
        nc = Tool(tools, T("↓ Тестов NC", "↓ Test NC"), () => Save("nc", "Contour-SIM", Encoding.ASCII.GetBytes(plan.Program(Read()))));
        setup = Tool(tools, T("↓ Установъчен лист", "↓ Setup sheet"), () => { var current = Read(); _ = plan.Program(current); Save("txt", "CAM-Setup", Encoding.UTF8.GetBytes("\uFEFF" + Report())); });
        Tool(tools, T("Отказ", "Cancel"), Close);
        var ribbon = new WrapPanel { Background = PanelColor, Margin = new Thickness(0, 0, 0, 1) };
        Docked(ribbon, Dock.Top);
        void Icon(string icon, string caption, Action action)
        {
            var b = Tool(ribbon, caption, action); b.Background = PanelColor; b.Foreground = TextColor; b.Padding = new Thickness(8, 3, 8, 2);
            var col = new StackPanel(); col.Children.Add(app.ToolIcon(icon, 26)); col.Children.Add(new TextBlock { Text = caption, FontSize = 11.6, Margin = new Thickness(0, 3, 0, 0) }); b.Content = col;
        }
        Icon("Body", T("От модел", "Use model"), FromModel);
        Icon("Shell", T("+ Джоб", "+ Pocket"), () => Add(Milling.Pocket));
        Icon("Circle", T("+ Кръгъл", "+ Circular"), () => Add(Milling.RoundPocket));
        Icon("Rectangle", T("+ Контур", "+ Contour"), () => Add(Milling.Outer));
        Icon("Extrude", T("+ Чело", "+ Face"), () => Add(Milling.Face));
        Icon("Hole", T("+ Отвор", "+ Hole"), () => Add(Milling.Bore));
        Icon("Thread", T("Открий отвори", "Find holes"), FindHoles);
        Icon("Fit", T("Побери", "Fit"), FitCam);
        Icon("Dim", T("Ходове", "Paths"), () => { pathsVisible = !pathsVisible; RenderCam(); });
        Docked(new ScrollViewer { Width = 221, Background = PanelColor, Content = left, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Left);
        Heading(T("ОПЕРАЦИИ   /   G54", "OPERATIONS   /   G54"), left);
        left.Children.Add(new ScrollViewer { MaxHeight = 159, Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var edit = Row(left); Tool(edit, "↑", () => Reorder(-1)); Tool(edit, "↓", () => Reorder(1)); Tool(edit, T("Изтрий", "Delete"), Delete);
        left.Children.Add(details);
        kind = Choice(Enum.GetValues<Milling>().Select(OpName).ToArray(), 0, details);
        Pair(details, T("Център  X   /   Y", "Center  X   /   Y"), "cx", 0, "cy", 0, 86);
        Pair(details, T("Размер  X или Ø   /   Y", "Size  X or Ø   /   Y"), "w", 0, "h", 0, 86);
        Heading(T("Дълбочина от горния ръб", "Depth from top"), details); fields["z"] = Field("", details);
        Info(details, T("X и Y се мерят от долния ляв ъгъл на заготовката.", "X and Y are measured from the lower left of the stock."));
        left.Children.Add(quality); left.Children.Add(problems);
        Heading("CONTOUR SIM 3X   /   v1");
        Info(options, T("Виртуална фреза  ·  само за симулация", "Virtual mill  ·  simulation only"));
        section = Choice([T("Установка", "Setup"), T("Инструмент", "Tool"), T("Машина", "Machine"), T("Проверка", "Inspection")]);
        options.Children.Add(settings);
        var stock = Page("stock");
        Heading(T("Сравнение с модел", "Compare with CAD"), stock);
        int id = Array.IndexOf(app.design.Keys, j.Source);
        var sources = new List<string> { T("Само заготовка", "Stock only") };
        sources.AddRange(app.design.Keys.Select((s, i) => T("Тяло ", "Body ") + (i + 1)));
        if (j.Source != "" && id < 0) sources.Add(T("Липсващо тяло", "Missing body"));
        source = Choice(sources.ToArray(), j.Source == "" ? 0 : id < 0 ? sources.Count - 1 : id + 1, stock);
        Pair(stock, T("Заготовка  X   /   Y", "Stock  X   /   Y"), "x", j.Width, "y", j.Height);
        Pair(stock, T("Дебелина   /   Горен припуск", "Thickness   /   Top allowance"), "thick", j.Thickness, "top", j.Top);
        Heading(T("Нула G54   /   Z отгоре", "G54 origin   /   Z at top"), stock);
        origin = Choice([T("Долу вляво", "Lower left"), T("Център", "Center")], j.Center ? 1 : 0, stock);
        Heading(T("Височина за бърз ход Z", "Rapid clearance Z"), stock); fields["safe"] = Field(N(j.Safe), stock);
        Heading(T("Скоби   X   Y   ΔX   ΔY   Z", "Fixtures   X   Y   ΔX   ΔY   Z"), stock);
        fixtures = Field(string.Join("\n", j.Clamps.Select(c => string.Join(" ", new[] { c.X, c.Y, c.W, c.H, c.Z }.Select(N)))), stock);
        fixtures.AcceptsReturn = true; fixtures.Height = 75; fixtures.MaxLength = 2000; fixtures.FontFamily = new FontFamily("Consolas"); fixtures.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Info(stock, T("Една скоба на ред. Z е височината над заготовката. Моделът е центриран по X и Y.", "One fixture per row. Z is height above stock. The CAD body is centered in X and Y."));
        var tool = Page("tool");
        Heading(T("Библиотека   /   Плоска фреза", "Library   /   Flat end mill"), tool);
        var library = Choice([T("По избор", "Custom"), "T1   Ø4", "T2   Ø6", "T3   Ø8", "T4   Ø12"], 0, tool);
        Pair(tool, T("Диаметър   /   Режеща част", "Diameter   /   Flute length"), "d", j.Diameter, "flute", j.Flute);
        Pair(tool, T("Изнасяне   /   Ø държач", "Stickout   /   Holder Ø"), "stick", j.Stick, "holder", j.Holder);
        Pair(tool, T("Стъпка Z   /   Стъпка XY", "Stepdown   /   Stepover"), "stepZ", j.StepZ, "stepXY", j.StepXY);
        Pair(tool, T("Подаване XY   /   Z    mm/min", "Feed XY   /   Z    mm/min"), "feed", j.Feed, "plunge", j.Plunge);
        Heading(T("Обороти / min", "Spindle RPM"), tool); fields["rpm"] = Field(N(j.Rpm), tool);
        Heading(T("Материал", "Material"), tool); material = Field(j.Material, tool); material.MaxLength = 60;
        Info(tool, T("Един инструмент за всички операции. Примерните режими са за виртуален тест.", "One tool for all operations. Sample speeds and feeds are for virtual tests."));
        library.SelectionChanged += (_, _) => { if (library.SelectedIndex > 0) { double d = new[] { 0, 4, 6, 8, 12 }[library.SelectedIndex]; Set("d", d); Set("stepXY", d * .4); Set("flute", d * 2.5); Set("stick", d * 4); Set("stepZ", d * .25); } };
        var limits = Page("limits");
        Pair(limits, T("Ход X   /   Ход Y", "X travel   /   Y travel"), "tx", j.XTravel, "ty", j.YTravel);
        Pair(limits, T("Ход под Z0   /   над Z0", "Below Z0   /   above Z0"), "below", j.Below, "above", j.Above);
        Pair(limits, T("Макс. подаване   /   обороти", "Feed limit   /   RPM limit"), "maxF", j.FeedLimit, "maxS", j.RpmLimit);
        Heading(T("Бърз ход   mm/min", "Rapid speed   mm/min"), limits); fields["rapid"] = Field(N(j.Rapid), limits);
        Info(limits, T("Заготовката е в центъра на виртуалния ход XY. Лимитите са за върха на инструмента. Няма управление на CNC машина.", "Stock is centered in virtual XY travel. Limits apply to the tool tip. No machine connection."));
        Page("check"); section.SelectionChanged += (_, _) => ShowTab(); ShowTab();
        foreach (var f in fields.Values.Append(fixtures).Append(material)) f.TextChanged += (_, _) => Invalidate();
        kind.SelectionChanged += (_, _) => { Adapt(); Invalidate(); };
        source.SelectionChanged += (_, _) => Invalidate(); origin.SelectionChanged += (_, _) => Invalidate();
        var nav = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Background = PanelColor, Margin = new Thickness(3) };
        Docked(nav, Dock.Bottom); play = Tool(nav, T("▶ Старт", "▶ Play"), Toggle, true);
        nav.Children.Add(playhead); nav.Children.Add(progress);
        Tool(nav, "|◀", () => Jump(0)); Tool(nav, "▶|", () => Jump(plan?.Path.Count ?? 0)); Tool(nav, "ISO", () => View(-.92, .76)); Tool(nav, "XY", () => View(-Math.PI / 2, 1.57079));
        playhead.ValueChanged += (_, _) => { if (!filling && plan != null) { fraction = 1; RenderCam(); } };
        playhead.PreviewMouseDown += (_, _) => Stop();
        timer.Tick += (_, _) => Tick(); Closed += (_, _) => timer.Stop();
        InitCamScene(); Select(0); Invalidate(); Loaded += (_, _) => Calculate();
    }
    void Adapt()
    {
        var type = (Milling)kind.SelectedIndex;
        fields["cx"].IsEnabled = fields["cy"].IsEnabled = type != Milling.Face;
        fields["w"].IsEnabled = type is not (Milling.Face or Milling.Bore);
        fields["h"].IsEnabled = type is Milling.Outer or Milling.Inner or Milling.Pocket;
    }
    void Set(string key, double v) => fields[key].Text = N(v);
    double Number(string s)
    {
        if (!double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || Math.Abs(v) > 1e6) throw new InvalidDataException(T("Проверете числото ", "Check number ") + s);
        return v;
    }
    double D(string key) => Number(fields[key].Text);
    void Commit()
    {
        if (kind.SelectedIndex < 0) throw new InvalidDataException("CAM");
        var type = (Milling)kind.SelectedIndex;
        double width = type == Milling.Bore ? D("d") : type == Milling.Face ? D("x") : D("w");
        double height = type is Milling.Bore or Milling.RoundOuter or Milling.RoundPocket ? width : type == Milling.Face ? D("y") : D("h");
        ops[at] = new(type, type == Milling.Face ? width / 2 : D("cx"), type == Milling.Face ? height / 2 : D("cy"), width, height, D("z"));
    }
    void Select(int i)
    {
        filling = true; at = i; var o = ops[i]; kind.SelectedIndex = (int)o.Kind;
        Set("cx", o.X); Set("cy", o.Y); Set("w", o.W); Set("h", o.H); Set("z", o.Depth); Adapt();
        list.Children.Clear();
        for (int k = 0; k < ops.Count; k++)
        {
            int n = k; var b = Tool(list, $"{k + 1}   {OpName(ops[k].Kind)}", () => { Commit(); Select(n); }, k == i);
            b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(6, 4, 5, 4);
        }
        filling = false;
    }
    void Add(Milling type)
    {
        Commit(); if (ops.Count >= 100) return;
        ops.Add(new(type, D("x") / 2, D("y") / 2, D("x") * .5, D("y") * .5, Math.Min(2, D("thick")))); Select(ops.Count - 1); Invalidate();
    }
    void Reorder(int delta)
    {
        int n = at + delta; if (n < 0 || n >= ops.Count) return;
        Commit(); (ops[n], ops[at]) = (ops[at], ops[n]); Select(n); Invalidate();
    }
    void Delete() { if (ops.Count < 2) return; ops.RemoveAt(at); Select(Math.Min(at, ops.Count - 1)); Invalidate(); }
    Body Target()
    {
        int id = source.SelectedIndex - 1;
        if (id >= app.bodies.Length) throw new InvalidDataException(T("Изберете налично тяло.", "Select an existing body."));
        return id < 0 ? null : app.bodies[id];
    }
    void FromModel()
    {
        if (source.SelectedIndex == 0 && app.bodies.Length > 0) source.SelectedIndex = Math.Max(0, app.active) + 1;
        var b = Target() ?? throw new InvalidDataException(T("Първо създайте тяло.", "Create a solid first."));
        var job = CamJob.ForBody(b, app.design.Keys[source.SelectedIndex - 1]);
        Set("x", job.Width); Set("y", job.Height); Set("thick", job.Thickness); Set("top", 0); Invalidate();
    }
    void FindHoles()
    {
        var b = Target() ?? throw new InvalidDataException(T("Изберете тяло в „Установка“.", "Select a body in Setup."));
        var found = Read().Holes(b);
        if (found.Length == 0) throw new InvalidDataException(T("Няма отвор с диаметъра на инструмента отгоре.", "No matching vertical hole on the top face."));
        ops.RemoveAll(o => o.Kind == Milling.Bore); ops.AddRange(found);
        Select(ops.Count - 1); Invalidate();
    }
    internal CamJob Read()
    {
        Commit(); Target();
        Fixture Parse(string s)
        {
            var v = s.Split([' ', '\t', ';'], StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
            if (v.Length != 5) throw new InvalidDataException(T("Скоба — 5 числа на ред", "Fixture — 5 values per line"));
            return new(v[0], v[1], v[2], v[3], v[4]);
        }
        return new()
        {
            Source = source.SelectedIndex > 0 ? app.design.Keys[source.SelectedIndex - 1] : "",
            Ops = ops.ToArray(),
            Clamps = fixtures.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray(),
            Material = material.Text.Trim(),
            Center = origin.SelectedIndex == 1,
            Width = D("x"),
            Height = D("y"),
            Thickness = D("thick"),
            Top = D("top"),
            Safe = D("safe"),
            Diameter = D("d"),
            Flute = D("flute"),
            Stick = D("stick"),
            Holder = D("holder"),
            StepZ = D("stepZ"),
            StepXY = D("stepXY"),
            Feed = D("feed"),
            Plunge = D("plunge"),
            Rpm = D("rpm"),
            XTravel = D("tx"),
            YTravel = D("ty"),
            Above = D("above"),
            Below = D("below"),
            Rapid = D("rapid"),
            FeedLimit = D("maxF"),
            RpmLimit = D("maxS")
        };
    }
    void Invalidate()
    {
        if (filling) return;
        Stop(); plan = null; nc.IsEnabled = review.IsEnabled = setup.IsEnabled = play.IsEnabled = playhead.IsEnabled = false;
        code.Visibility = Visibility.Collapsed; code.Clear(); problems.Children.Clear(); pages["check"].Children.Clear();
        quality.Background = Paint("#FFF0CB"); quality.Foreground = Paint("#815300"); quality.Text = T("Неактуално", "Out of date");
        status.Text = T("Променени данни   ·   Натиснете „Изчисли“", "Settings changed   ·   Select Calculate");
        ClearCam();
    }
    async void Calculate()
    {
        if (running) return;
        Invalidate();
        try
        {
            var input = Read(); var target = Target();
            running = true; root.IsEnabled = false; Cursor = Cursors.Wait; status.Text = T("Изчисляване и проверка…", "Calculating and checking…");
            var result = await Task.Run(() => new MillPlan(input, target));
            Display(result);
        }
        catch (Exception e) { Invalidate(); status.Text = e.Message; }
        finally { running = false; root.IsEnabled = true; Cursor = null; }
    }
    internal void Display(MillPlan p)
    {
        plan = p; fraction = 1; var j = p.Job;
        nc.IsEnabled = review.IsEnabled = setup.IsEnabled = p.Valid;
        play.IsEnabled = playhead.IsEnabled = true;
        quality.Background = Paint(p.Valid ? "#D6F1E5" : "#FFE2D9"); quality.Foreground = Paint(p.Valid ? "#08644F" : "#A42C1A");
        quality.Text = p.Valid ? T("✓  Няма засечен проблем", "✓  Simulation clear") : T("!  Износът е блокиран", "!  Export blocked");
        problems.Children.Clear(); var check = pages["check"]; check.Children.Clear();
        foreach (var issue in p.Issues)
        {
            string msg = Reason(issue.Code); Info(check, msg);
            Tool(problems, msg, () => ShowIssue(issue));
        }
        Heading(T("РЕЗУЛТАТ   /   3 ОСИ", "RESULT   /   3 AXES"), check);
        Info(check, T("Ходове   ", "Moves   ") + p.Path.Count + "\n" + T("Дължина   ", "Length   ") + $"{p.Distance:0.##} mm\n" + T("Време   ", "Time   ") + $"{p.Seconds:0.#} s\n" + T("Отнет обем   ", "Removed   ") + $"{p.Stock.Removed:0.#} mm³\n" + T("Мрежа   ", "Grid   ") + $"{p.Stock.DX:0.###} × {p.Stock.DY:0.###} mm");
        if (j.Source != "") Info(check, T("Макс. остатък   ", "Max. remaining   ") + $"{p.MaxRest:0.###} mm\n" + T("Подрязване   ", "Gouge   ") + $"{p.MaxGouge:0.###} mm");
        Info(check, T("Оценка по височинна мрежа. Времето не включва ускорения. Няма квалифицирана машина.", "Height grid estimate. Timing excludes acceleration. No qualified machine."));
        filling = true; playhead.Maximum = p.Path.Count; playhead.Value = p.Valid ? p.Path.Count : Math.Clamp(p.Issues[0].Segment + 1, 1, p.Path.Count); filling = false;
        FitCam(); if (!p.Valid) ShowIssue(p.Issues[0]); else RenderCam();
    }
    internal string Report()
    {
        var j = plan.Job;
        var lines = new List<string>{"CONTOUR CAD 0.9.1    /    "+CamJob.Post,T("САМО ЗА СИМУЛАЦИЯ. НЯМА КВАЛИФИЦИРАНА МАШИНА.","SIMULATION ONLY. NO QUALIFIED MACHINE."),
            T("Заготовка","Stock")+$"   {j.Width} × {j.Height} × {j.Thickness} mm   ·   {j.Material}",
            "G54   "+(j.Center?T("център","center"):T("долу вляво","lower left"))+"    Z0 "+T("отгоре","at top")+$"    Z+{j.Safe} mm",
            T("Плоска фреза","Flat end mill")+$"   Ø{j.Diameter}   L {j.Flute}   "+T("Изнасяне","Stickout")+$" {j.Stick}   "+T("Държач","Holder")+$" Ø{j.Holder} mm",
            $"S {j.Rpm} rpm    F {j.Feed}    Z {j.Plunge} mm/min    ΔZ {j.StepZ}   ΔXY {j.StepXY} mm",
            $"X {j.XTravel}   Y {j.YTravel}   Z -{j.Below} … +{j.Above} mm    Fmax {j.FeedLimit}    Smax {j.RpmLimit}",
            T("Скоби от долния ляв ъгъл","Fixtures from lower left")+"    X    Y    ΔX    ΔY    Z"};
        foreach (var c in j.Clamps) lines.Add($"    {c.X}    {c.Y}    {c.W}    {c.H}    {c.Z}");
        lines.Add(T("Операции от долния ляв ъгъл", "Operations from lower left"));
        foreach (var o in j.Ops) lines.Add($"{OpName(o.Kind)}    X{o.X}  Y{o.Y}   {o.W} × {o.H}    Z-{o.Depth}");
        lines.Add($"{plan.Distance:0.###} mm    ~{plan.Seconds:0.#} s    ΔV ≈ {plan.Stock.Removed:0.##} mm³");
        if (j.Source != "") lines.Add(T("Източник", "Source") + $" #{j.Source}   " + T("Остатък", "Remaining") + $" {plan.MaxRest:0.###} mm   " + T("Подрязване", "Gouge") + $" {plan.MaxGouge:0.###} mm");
        return string.Join("\r\n", lines);
    }
}




