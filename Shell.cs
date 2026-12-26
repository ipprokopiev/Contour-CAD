partial class Studio
{
    readonly DockPanel layout = new(), headerBar = new();
    readonly StackPanel optionsBar = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 9, 0) };
    readonly StackPanel top = new(), tabs = new(), tools = new(), tree = new(), properties = new(), timeline = new(), foot = new();
    readonly Grid stage = new();
    readonly ScrollViewer inspector = new(), historyBar = new();
    readonly TextBlock status = new() { Margin = new Thickness(10, 6, 4, 6) }, coords = new() { Margin = new Thickness(10, 6, 4, 6) };
    static readonly Dictionary<string, Brush> palette = new();
    public static Brush B(string hex)
    {
        if (!palette.TryGetValue(hex, out var b)) { b = (Brush)new BrushConverter().ConvertFromString(hex); b.Freeze(); palette.Add(hex, b); }
        return b;
    }
    void Layout()
    {
        Content = layout;
        void Add(FrameworkElement el, Dock dock) { DockPanel.SetDock(el, dock); layout.Children.Add(el); }
        foreach (var p in new[] { top, tabs, tools, timeline, foot }) p.Orientation = Orientation.Horizontal;
        Add(headerBar, Dock.Top);
        DockPanel.SetDock(top, Dock.Left); DockPanel.SetDock(optionsBar, Dock.Right);
        Add(new ScrollViewer { Content = tabs, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Top);
        Add(new ScrollViewer { Content = tools, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Top);
        Add(foot, Dock.Bottom);
        historyBar.Content = timeline; historyBar.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        historyBar.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto; historyBar.Margin = new Thickness(0, 1, 0, 0);
        Add(historyBar, Dock.Bottom);
        var browser = new ScrollViewer { Content = tree, Width = 207, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 1, 1, 0) };
        Add(browser, Dock.Left);
        inspector.Content = properties; inspector.Width = 239; inspector.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        inspector.Margin = new Thickness(1, 1, 0, 0); Add(inspector, Dock.Right);
        stage.Children.Add(board); layout.Children.Add(stage);
        stage.Margin = new Thickness(0, 1, 0, 0);
        browser.SetBinding(Control.BackgroundProperty, new System.Windows.Data.Binding("Background") { Source = tree });
    }
    TextBlock Label(Panel parent, string text, bool title = false, string color = null)
    {
        var t = new TextBlock
        {
            Text = text,
            Foreground = color == null ? Ink : B(color),
            Margin = new Thickness(11, title ? 12 : 6, 8, 6),
            FontWeight = title ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap
        };
        parent.Children.Add(t); return t;
    }
    Button Btn(Panel parent, string text, Action action, bool on = false, string tip = null)
    {
        bool quick = parent == top || parent == optionsBar;
        var b = new Button
        {
            Content = text,
            Padding = new Thickness(quick ? 9 : 10, 6, quick ? 9 : 10, 6),
            Margin = new Thickness(2, 3, 2, 3),
            Background = on ? PrimaryFill : parent == tree || quick ? Paper : Soft,
            Foreground = on ? Brushes.White : Ink,
            BorderThickness = new Thickness(0),
            ToolTip = tip ?? text,
            Cursor = Cursors.Hand
        };
        Accessible(b, text == "" ? tip ?? "" : text);
        if (quick) { b.VerticalAlignment = VerticalAlignment.Center; b.FontWeight = FontWeights.Medium; b.Margin = new Thickness(1, 3, 1, 3); }
        b.Click += (_, _) => Guard(action); parent.Children.Add(b); return b;
    }
    void Examples()
    {
        var menu = new ContextMenu();
        var items = new[]{
            ("Enclosure",L("Ламарина · Вентилиран корпус","Sheet metal · Vented enclosure")),
            ("PullPlates",L("Изтегляне · Две плочи","Extrude · Two plates")),
            ("Cube20",L("3D печат · Куб 20 mm","3D print · Cube 20 mm")),
            ("PrintKit",L("3D печат · Монтажен комплект","3D print · Mounting kit")),
            ("MillPlate",L("CAM · Джоб и четири отвора","CAM · Pocket and four holes")),
            ("MillClamp",L("CAM · Сблъсък със скоба","CAM · Fixture collision")),
            ("Channel",L("Ламарина · U профил с отвори","Sheet metal · Channel with holes")),
            ("BracketZ",L("Ламарина · Z планка","Sheet metal · Z bracket")),
            ("Bench",L("Рамка · Заварена маса","Frame · Welded workbench")),
            ("Hinge",L("Шарнир · Сглобка и движение","Hinge · Assembly and motion")),
            ("Press",L("Плъзгач · Проверка за сблъсъци","Slider · Interference test")),
            ("Parametric",L("ƒx   Регулируема плоча","ƒx   Parametric plate")),
            ("Pattern",L("ƒx   Кръгов масив","ƒx   Circular pattern")),
            ("Flange",L("Фланец · Завъртане и кръгов масив","Flange · Revolve and circular pattern")),
            ("Mount",L("Монтажна плоча · Отвори","Mount · Holes")),
            ("SideBoss",L("Страничен цилиндър · Скица на стена","Side boss · Face sketch")),
            ("Sweep",L("Огънат прът · По път","Bent rod · Sweep")),
            ("Loft",L("Преход · По сечения","Transition · Loft")),
            ("Shell",L("Кутия · Кухина","Box · Shell")),
            ("Thread-M10",L("M10 · Външна дясна резба","M10 · Right-hand external thread")),
            ("Thread-left",L("M10 · Вътрешна лява резба","M10 · Left-hand internal thread"))
        };
        foreach (var (id, title) in items) Item(menu, title, () => OpenExample(id));
        menu.IsOpen = true;
    }
    void OpenExample(string id)
    {
        if (!Discard()) return;
        var path = Path.Combine(AppContext.BaseDirectory, "Examples", id + ".contour9");
        if (!File.Exists(path)) path = Path.ChangeExtension(path, ".contour8");
        if (!File.Exists(path)) path = Path.ChangeExtension(path, ".contour7");
        if (!File.Exists(path)) path = Path.ChangeExtension(path, ".contour6");
        if (!File.Exists(path)) path = Path.ChangeExtension(path, ".contour5");
        if (!File.Exists(path)) path = Path.ChangeExtension(path, ".contour4");
        Work(() => Project.Read(path, kernel), frames =>
        {
            Adopt(frames, path);
            if (id == "PullPlates") ShowModel();
            if (id == "Enclosure") Dispatcher.BeginInvoke(new Action(() => OpenMetal(false)));
        });
    }
    void Browser()
    {
        var header = Label(tree, L("Структура", "Browser"), true);
        header.Background = Paper; header.Padding = new Thickness(11, 7, 0, 7); header.Margin = new Thickness(0); header.FontSize = 15;
        Label(tree, (name == "" ? L("Без име", "Untitled") : name), true);
        void Row(string title, string icon, Action click, bool selected, ContextMenu menu = null)
        {
            var b = Btn(tree, "", click, false, title); b.Background = selected ? Selected : Paper; b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Padding = new Thickness(12, 2, 2, 2); b.Margin = new Thickness(5, 1, 5, 1); b.Foreground = selected ? AccentInk : Ink;
            var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(ToolIcon(icon, 16));
            row.Children.Add(new TextBlock { Text = title, Margin = new Thickness(8, 3, 0, 3) }); b.Content = row; b.ContextMenu = menu;
        }
        Btn(tree, (showVariables ? "▾   " : "▸   ") + Tr("Parameters") + "   (" + design.Variables.Length + ")", () => { showVariables = !showVariables; Refresh(); }).HorizontalContentAlignment = HorizontalAlignment.Left;
        if (showVariables)
        {
            var env = new Parameters(design.Variables);
            foreach (var v in design.Variables) Row($"{v.Name}   {env.Display(v):G6} " + (v.Unit == "1" ? "" : v.Unit), "Parameters", () => ParametersDialog(), false);
            if (design.Variables.Length == 0) Row(L("Добави параметър", "Add parameter"), "Parameters", () => ParametersDialog(), false);
        }
        if(!Only2D) Btn(tree, (showParts ? "▾   " : "▸   ") + L("Тела", "Bodies") + "   (" + bodies.Length + ")", () => { showParts = !showParts; Refresh(); }).HorizontalContentAlignment = HorizontalAlignment.Left;
        if (showParts) for (int i = 0; i < bodies.Length; i++)
            {
                int k = i;
                var menu = new ContextMenu();
                Item(menu, L("Избери", "Select"), () => Activate(k));
                Item(menu, L("Покажи / скрий", "Show / hide"), () => Toggle(k));
                Item(menu, L("Изтрий", "Delete"), () => Record("Remove", [], [], [], [k]));
                Row((hidden.Contains(i) ? "○   " : "●   ") + BodyName(i), "Body", () => Activate(k), i == active && model, menu);
            }
        if (design.Print != null) Btn(tree, L("3D печат", "3D print") + "   (" + design.Print.Items.Length + ")", () => OpenPrint(), true);
        if (design.Steps.Length > 0)
        {
            Btn(tree, (showSteps ? "▾   " : "▸   ") + L("Операции", "Features") + "   (" + design.Steps.Length + ")", () => { showSteps = !showSteps; Refresh(); }).HorizontalContentAlignment = HorizontalAlignment.Left;
            if (showSteps) for (int j = 0; j < design.Steps.Length; j++)
                {
                    int k = j; var f = design.Steps[j];
                    var context = new ContextMenu();
                    Item(context, Tr("Parameters"), () => ParametersDialog(k));
                    Item(context, f.Suppressed ? L("Включи операцията", "Unsuppress") : L("Изключи операцията", "Suppress"), () => Suppress(k));
                    if (k > 0) Item(context, L("Премести нагоре", "Move up"), () => MoveStep(k, -1));
                    if (k + 1 < design.Steps.Length) Item(context, L("Премести надолу", "Move down"), () => MoveStep(k, 1));
                    Row((f.Suppressed ? "⏸   " : "") + $"{j + 1}   " + Tr(f.Op), f.Op, () => ParametersDialog(k), false, context);
                }
        }
        Btn(tree, (showSketch ? "▾   " : "▸   ") + Tr("Sketch") + " 1   /   " + doc.Axes, () => { showSketch = !showSketch; Refresh(); }).HorizontalContentAlignment = HorizontalAlignment.Left;
        if (showSketch) for (int i = 0; i < doc.Items.Length; i++)
            {
                int k = i;
                var menu = new ContextMenu();
                Item(menu, Tr("Edit"), () => SelectItem(k));
                if(!Only2D) Item(menu, Tr("Extrude"), () => { SelectItem(k); ShowModel(); });
                Item(menu, Tr("Delete"), () => { SelectItem(k); Delete(); });
                Row(Kind(doc.Items[k].Type) + " " + (k + 1), doc.Items[k].Type.ToString(), () => SelectItem(k), !model && selected == i, menu);
            }
    }
    bool showVariables = true, showSteps = true, showParts = true, showSketch = true;
    void Item(ContextMenu m, string label, Action action)
    {
        var item = new MenuItem { Header = label }; item.Click += (_, _) => Guard(action); m.Items.Add(item);
    }
    public void SketchMenu()
    {
        var m = new ContextMenu();
        Item(m, L("Избор", "Select"), () => SetTool(null));
        if (selected >= 0) { if(!Only2D) Item(m, Tr("Extrude"), ShowModel); else Item(m,L("Размер","Dimension"),StartDimension); Item(m, Tr("Delete"), Delete); }
        foreach (var t in Enum.GetValues<ShapeType>()) Item(m, Kind(t), () => SetTool(t));
        Item(m, L("Побери", "Fit"), board.Fit); m.IsOpen = true;
    }
    void SceneMenu()
    {
        var m = new ContextMenu();
        Item(m, Tr("Sketch"), ShowSketch);
        foreach (var k in new[] { "FaceSketch", "Shell", "Thread", "Mirror", "Rectangular", "Circular" }) Item(m, Tr(k), () => Command(k));
        foreach (var op in new[] { "Hole", "Fillet", "Chamfer", "Cut", "Join", "Intersect" }.Take(bodies.Length > 1 ? 6 : 3))
            Item(m, Tr(op), () => Command(op));
        Item(m, L("Изометрия", "Isometric"), () => View(-.785, .615));
        Item(m, L("Отгоре", "Top"), () => View(-Math.PI / 2, 1.57079));
        Item(m, L("Отпред", "Front"), () => View(-Math.PI / 2, 0));
        Item(m, L("Отдясно", "Right"), () => View(0, 0));
        Item(m, L("Износ STL", "Export STL"), () => Export(false)); m.IsOpen = true;
    }
    string Hint() => command == "Extrude" ? L("Влачете стрелка   •   Десен бутон за въртене   •   Enter за прилагане   •   Esc за отказ", "Drag an arrow   •   Right drag to orbit   •   Enter to apply   •   Esc to cancel") : model ? L("Влачене за въртене   •   Среден бутон за преместване   •   Ctrl за няколко ръба", "Drag to orbit   •   Middle mouse to pan   •   Ctrl for multiple edges") :
        Only2D ? board.DimensionMode ? L("Посочете линия, страна или окръжност","Pick a line, side or circle") :
        L("L линия · R правоъгълник · C окръжност · D размер · Tab следващ размер · Esc отказ","L line · R rectangle · C circle · D dimension · Tab next value · Esc cancel") :
        board.Tool == null ? L("Избор   •   D за размер   •   E за изтегляне", "Select   •   D for dimension   •   E to extrude") :
        Kind(board.Tool.Value) + L("   •   Esc за избор", "   •   Esc to select");
    public void Position(Point p, double step)
    {
        var axes = doc.Axes;
        coords.Text = $"{axes[0]}  {p.X:0.###}     {axes[1]}  {p.Y:0.###}    mm" + (step > 0 ? "      " + L("Стъпка", "Step") + $"  {step:G4} mm" : "");
    }
    void Refresh()
    {
        EndPull();
        Caption(); apply = null;
        foreach (var bar in new[] { top, optionsBar, tabs, tools, tree, properties, timeline, foot }) bar.Children.Clear();
        StyleWindow(this);
        headerBar.Children.Clear(); headerBar.Children.Add(top); headerBar.Children.Add(optionsBar);
        layout.Background = Line; headerBar.Background = top.Background = Paper; tabs.Background = Soft;
        tools.Background = tree.Background = inspector.Background = historyBar.Background = Paper; foot.Background = Soft;
        coords.Foreground = status.Foreground = Muted;
        var logo = Mark(29); logo.Margin = new Thickness(14, 6, 8, 6); top.Children.Add(logo);
        var title = Label(top, "Contour CAD", true); title.Margin = new Thickness(0, 0, 16, 0); title.VerticalAlignment = VerticalAlignment.Center; title.FontSize = 16;
        var createNew = Btn(top, L("＋  Нов", "＋  New"), () => Welcome(false), tip: "Ctrl + N"); createNew.Background = Selected; createNew.Foreground = AccentInk;
        Btn(top, L("Отвори", "Open"), Open, tip: "Ctrl + O");
        var save = Btn(top, L("Запиши", "Save"), Save, tip: "Ctrl + S  ·  " + L("Запиши като", "Save as") + "  Ctrl + Shift + S");
        save.ContextMenu = new ContextMenu();
        Item(save.ContextMenu, L("Запиши като…", "Save as…"), SaveAs);
        var undo = Btn(top, "\uE7A7", () => History(false), tip: L("Отмени", "Undo") + "   Ctrl + Z"); undo.IsEnabled = past.Count != 0;
        var redo = Btn(top, "\uE7A6", () => History(true), tip: L("Възстанови", "Redo") + "   Ctrl + Y"); redo.IsEnabled = future.Count != 0;
        foreach (var control in new[] { undo, redo }) { control.FontFamily = new FontFamily("Segoe MDL2 Assets"); control.FontSize = 15; Accessible(control, (string)control.ToolTip); }
        if(!Only2D) Btn(optionsBar, L("Примери  ▾", "Examples  ▾"), Examples);
        updateButton = Btn(optionsBar, L("↓  Обновления", "↓  Updates"), ShowUpdates, tip: L("Провери за нова версия в GitHub", "Check GitHub for a new version"));
        UpdateBadge();
        Btn(optionsBar, en ? "Български" : "English", () => { en = !en; if (model) ShowScene(false); else Refresh(); });
        Btn(optionsBar, dark ? L("☀  Светла", "☀  Light") : L("◐  Тъмна", "◐  Dark"), () => { dark = !dark; if (model) ShowScene(false); else Refresh(); });
        var document = Label(headerBar, (name == "" ? L("Без име", "Untitled") : name) + (Dirty ? "   *" : ""), true);
        document.Margin = new Thickness(14, 0, 8, 0); document.VerticalAlignment = VerticalAlignment.Center; document.TextAlignment = TextAlignment.Center; document.TextWrapping = TextWrapping.NoWrap; document.TextTrimming = TextTrimming.CharacterEllipsis; document.ToolTip = document.Text;
        Tabs();
        Ribbon(); Browser();
        var heading = Label(properties, command != "" ? L("Команда", "Command") : model ? L("Свойства", "Properties") : L("Палитра за скица", "Sketch palette"), true);
        heading.Background = Paper; heading.Padding = new Thickness(11, 7, 0, 7); heading.Margin = new Thickness(0); heading.FontSize = 15;
        if (command == "Constraints") RelationsPanel();
        else if (model || command != "") PanelTools(); else SketchTools();
        if (!model && doc.Items.Length > 0)
        {
            int dof = Constraints.Freedom(doc, new Parameters(design.Variables));
            if (dof >= 0) Label(properties, dof == 0 ? L("✓ Напълно определена", "✓ Fully constrained") : L("Степени на свобода   ", "Degrees of freedom   ") + dof, true, dof == 0 ? "#169D7F" : null);
        }
        Label(timeline, L("История", "History"), true);
        Btn(timeline, "|◀", () => Jump(0));
        Btn(timeline, "◀", () => History(false), tip: "Ctrl + Z").IsEnabled = past.Count > 0;
        Btn(timeline, "▶", () => History(true), tip: "Ctrl + Y").IsEnabled = future.Count > 0;
        var all = past.Reverse().Append(Current).Concat(future).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            int n = i; var state = all[i];
            var b = Btn(timeline, "", () => Jump(n), false, $"{n}   " + Tr(state.Op));
            b.Padding = new Thickness(6, 3, 6, 3); b.Content = ToolIcon(state.Op, 20); b.Background = i == past.Count ? Selected : Paper;
            var menu = new ContextMenu();
            int step = (state.Plan?.Steps.Length ?? 0) - 1;
            if (step >= 0 && step < design.Steps.Length) Item(menu, L("Редактирай параметрите", "Edit parameters"), () => ParametersDialog(step));
            Item(menu, L("Върни до тук", "Roll back here"), () => Jump(n));
            b.ContextMenu = menu;
            if (i > past.Count) b.Opacity = .4;
            if (i == past.Count) timeline.Children.Add(new Border { Width = 3, Background = PrimaryFill, Margin = new Thickness(0, 4, 2, 4) });
        }
        Btn(timeline, "▶|", () => Jump(all.Length - 1));
        if (future.Count == 0) historyBar.ScrollToRightEnd();
        foot.Children.Add(coords); foot.Children.Add(status); status.Text = Hint();
        if (model) coords.Text = BodyName(active) + "    ·    " + bodies[active].Volume.ToString("G7") + " mm³";
        else { Position(new(), 0); board.InvalidateVisual(); }
    }
}
