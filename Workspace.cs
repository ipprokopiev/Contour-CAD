partial class Studio
{
    internal bool Only2D => doc.SketchOnly && bodies.Length==0 && !model;
    bool extras;
    bool grid = true;
    void Switch(bool scene)
    {
        extras = false; command = "";
        if (!scene) ShowSketch();
        else if (bodies.Length > 0) ShowScene(!model);
        else if (selected >= 0) ShowModel();
    }
    void Tabs()
    {
        tabs.Children.Add(new Border { Width = 7 });
        void Tab(string title, Action click, bool on, bool enabled = true)
        {
            var b = Btn(tabs, title, click); b.Background = on ? Paper : Soft; b.IsEnabled = enabled;
            b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal; b.FontSize = 13;
            b.Foreground = on ? AccentInk : Ink;
            b.Margin = new Thickness(1, 4, 1, 4); b.Padding = new Thickness(8, 5, 8, 5);
            if (on) { b.BorderBrush = Line; b.BorderThickness = new Thickness(1); }
        }
        if(Only2D) Tab(L("2D скица","2D sketch"),()=>SetTool(null),true);
        else
        {
        Tab(L("Тела", "Solid"), () => Switch(true), model && !extras, bodies.Length > 0 || selected >= 0);
        Tab(L("Скица", "Sketch"), () => Switch(false), !model && !extras);
        Tab(L("Ламарина", "Sheet metal"), () => OpenMetal(false), false);
        Tab(L("Рамки", "Frames"), () => OpenMetal(true), false);
        Tab(L("Сглобка", "Assemble"), OpenAssembly, false, bodies.Length > 0);
        Tab(L("Производство", "Manufacture"), OpenCam, false);
        Tab(L("3D печат", "3D print"), () => OpenPrint(), false);
        Tab(L("Чертеж", "Drawing"), OpenDrawing, false, bodies.Length > 0);
        Tab(L("Изглед и обмен", "View & exchange"), () => { extras = true; Refresh(); }, extras);
        }
        var fx = Btn(tabs, "ƒx   " + Tr("Parameters"), () => ParametersDialog(), false, "Ctrl + P"); fx.Foreground = AccentInk; fx.FontWeight = FontWeights.SemiBold; fx.Padding = new Thickness(12, 4, 12, 4);
        if (model) Btn(tabs, L("↔   Габарити", "↔   Dimensions"), () => { measure = !measure; calculateFit = true; Orbit(); Refresh(); }, measure, "I");
        if (ActualWidth >= 1300) Label(tabs, "   " + doc.Axes + "   ·   mm");
        var search = Btn(tabs, L("⌕   Команди    S", "⌕   Commands    S"), Search);
        search.Background = Paper; search.Foreground = Muted; search.FontSize = 12; search.Padding = new Thickness(10, 4, 10, 4);
    }
    void Ribbon()
    {
        StackPanel row = null;
        void Group(string title)
        {
            var box = new StackPanel { Margin = new Thickness(4, 4, 4, 0) };
            tools.Children.Add(new Border { Child = box, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 0) });
            row = new StackPanel { Orientation = Orientation.Horizontal }; box.Children.Add(row);
            box.Children.Add(new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) });
        }
        void Tool(string icon, string title, Action action, bool on = false, bool enable = true)
        {
            var b = Btn(row, "", action, on, title); b.Padding = new Thickness(7, 1, 7, 2); b.Margin = new Thickness(1); b.MinWidth = 55;
            var col = new StackPanel(); col.Children.Add(ToolIcon(icon, 28));
            col.Children.Add(new TextBlock { Text = title, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center });
            b.Content = col; b.Background = on ? Selected : Paper; b.Foreground = on ? AccentInk : Ink;
            b.IsEnabled = enable;
        }
        void Op(string op, bool enabled = true) => Tool(op, Tr(op), () => Command(op), command == op, enabled);
        if (extras && !Only2D)
        {
            Group(L("Обмен", "Exchange"));
            Tool("Import", Tr("Import"), () => Import());
            Tool("Export", L("Износ STEP", "Export STEP"), () => Export(true), false, bodies.Length > 0);
            Tool("Export", L("Износ STL", "Export STL"), () => Export(false), false, active >= 0);
            Group(L("Навигация", "Navigate"));
            Tool("Fit", L("Побери", "Fit"), () => { if (model) View(-.785, .615); else board.Fit(); });
            if (model)
            {
                Tool("Line", L("Ръбове", "Edges"), () => { outlines = !outlines; ShowScene(false); }, outlines);
                Tool("Grid", L("Мрежа", "Grid"), () => { grid = !grid; ShowScene(false); }, grid);
                Tool("Body", L("Покажи всички", "Show all"), () => { hidden.Clear(); ShowScene(true); });
            }
            Group(L("Интерфейс", "Interface"));
            Tool("Circle", dark ? L("Светла", "Light") : L("Тъмна", "Dark"), () => { dark = !dark; if (model) ShowScene(false); else Refresh(); });
            Tool("Start", L("Назад", "Back"), () => { extras = false; Refresh(); });
        }
        else if (!model)
        {
            Group(L("Чертане", "Draw"));
            Tool("Select", L("Избор", "Select"), () => SetTool(null), board.Tool == null && command == "");
            foreach (var t in Enum.GetValues<ShapeType>()) Tool(t.ToString(), Kind(t), () => SetTool(t), board.Tool == t);
            Group(L("Зависимости", "Constraints"));
            if(Only2D) Tool("Dim",L("Размер · D","Dimension · D"),StartDimension,board.DimensionMode);
            Op("Constraints", selected >= 0);
            Tool("Snap", L("Прихващане", "Snap"), () => { board.Snap = !board.Snap; Refresh(); }, board.Snap);
            Tool("Dim", Only2D ? L("Покажи размери","Show dimensions") : L("Размери", "Dimensions"), () => { board.Dimensions = !board.Dimensions; Refresh(); }, board.Dimensions);
            if(Only2D)
            {
                Group(L("Промяна","Modify"));
                Tool("Delete",Tr("Delete"),Delete,false,selected>=0);
                Group(L("Изглед","View"));
                Tool("Grid",L("Мрежа","Grid"),()=>{board.ShowGrid=!board.ShowGrid;Refresh();},board.ShowGrid);
                Tool("Fit",L("Побери","Fit"),board.Fit);
                return;
            }
            Group(L("Създаване", "Create"));
            Tool("Extrude", Tr("Extrude"), ShowModel, command == "Extrude", selected >= 0);
            foreach (string k in new[] { "Revolve", "Sweep", "Loft" }) Op(k, selected >= 0);
            Group(L("Изглед", "View"));
            Tool("Fit", L("Побери", "Fit"), () => { if (pull != null) pull.Fit(); else board.Fit(); });
            Tool("Body", L("Към 3D", "Finish sketch"), () => Switch(true), false, bodies.Length > 0);
        }
        else
        {
            Group(L("Създаване", "Create"));
            Op("FaceSketch"); Op("Hole"); Op("Thread");
            Group(L("Промяна", "Modify"));
            foreach (string k in new[] { "Fillet", "Chamfer", "Shell" }) Op(k);
            Group(L("Копиране", "Pattern"));
            foreach (string k in new[] { "Mirror", "Rectangular", "Circular" }) Op(k);
            Group(L("Комбиниране", "Combine"));
            foreach (string k in new[] { "Join", "Cut", "Intersect" }) Op(k, bodies.Length > 1);
            Group(L("Изглед", "Display"));
            Tool("Fit", L("Побери", "Fit"), () => View(-.785, .615));
            Tool("Grid", L("Мрежа", "Grid"), () => { grid = !grid; ShowScene(false); }, grid);
        }
    }
    void Search()
    {
        var popup = new Window
        {
            Owner = this,
            Width = 390,
            Height = 425,
            Background = Paper,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = L("Команди", "Commands"),
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        StyleWindow(popup);
        var dock = new DockPanel { Margin = new Thickness(12) }; popup.Content = dock;
        var input = new TextBox { Padding = new Thickness(9), FontSize = 16, Margin = new Thickness(0, 0, 0, 8) };
        Accessible(input, L("Търсене на команда", "Search commands"));
        DockPanel.SetDock(input, Dock.Top); dock.Children.Add(input);
        var result = new TextBlock { Foreground = Muted, Margin = new Thickness(9, 5, 9, 6), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(result, Dock.Bottom); dock.Children.Add(result);
        var list = new ListBox { Background = Paper, Foreground = Ink, BorderThickness = new Thickness(0) }; dock.Children.Add(list);
        var actions = new List<(string, Action)>();
        void Add(string name, Action a) => actions.Add((name, a));
        Add(Tr("Parameters") + "   ·   fx", () => ParametersDialog());
        if (!model && selected >= 0) Add(Tr("Constraints"), () => Command("Constraints"));
        if (model)
        {
            foreach (var op in new[] { "FaceSketch", "Shell", "Hole", "Thread", "Mirror", "Rectangular", "Circular", "Chamfer", "Fillet", "Join", "Cut", "Intersect" }.Take(bodies.Length > 1 ? 12 : 9))
                Add(Tr(op) + "   ·   " + op, () => Command(op));
            Add(Tr("Sketch"), ShowSketch);
        }
        else
        {
            foreach (var t in Enum.GetValues<ShapeType>()) Add(Kind(t) + "   ·   " + t, () => { extras = false; SetTool(t); });
            if (!Only2D && selected >= 0) foreach (var op in new[] { "Extrude", "Revolve", "Sweep", "Loft" }) Add(Tr(op) + "   ·   " + op, () => Command(op));
            if (bodies.Length > 0) Add(L("Тела", "Solid"), () => Switch(true));
        }
        if(Only2D)
        {
            Add(L("Размер · D","Dimension · D"),StartDimension);
            Add(L("Побери · F","Fit · F"),board.Fit);
            Add(L("Прихващане","Snap"),()=>{board.Snap=!board.Snap;Refresh();});
            if(selected>=0) Add(Tr("Delete"),Delete);
        }
        else
        {
        Add(Tr("Print"), () => OpenPrint());
        Add(Tr("CAM"), OpenCam);
        Add(Tr("SheetMetal"), () => OpenMetal(false)); Add(Tr("FrameMetal"), () => OpenMetal(true));
        Add(Tr("Import"), () => Import());
        if (bodies.Length > 0) { Add(Tr("Assembly"), OpenAssembly); Add(L("Чертеж", "Drawing"), OpenDrawing); }
        if (bodies.Length > 0) Add(L("Износ STEP", "Export STEP"), () => Export(true));
        }
        void Filter()
        {
            list.Items.Clear();
            foreach (var (title, action) in actions.Where(a => a.Item1.Contains(input.Text, StringComparison.OrdinalIgnoreCase)))
                list.Items.Add(new ListBoxItem { Content = title, Tag = action, Padding = new Thickness(8) });
            list.SelectedIndex = list.Items.Count == 0 ? -1 : 0;
            result.Text = list.Items.Count == 0 ? L("Няма такава команда. Опитайте с друга дума.", "No matching commands. Try another word.") : L("↑ ↓  Избор      Enter  Изпълни      Esc  Затвори", "↑ ↓  Select      Enter  Run      Esc  Close");
        }
        void Choose() { if (list.SelectedItem is ListBoxItem item) { popup.Close(); ((Action)item.Tag)(); } }
        input.TextChanged += (_, _) => Filter(); list.MouseDoubleClick += (_, _) => Choose();
        popup.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) popup.Close();
            if (e.Key == Key.Enter) Choose();
            if (e.Key is Key.Up or Key.Down && list.Items.Count > 0)
            {
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, list.Items.Count - 1);
                list.ScrollIntoView(list.SelectedItem); e.Handled = true;
            }
        };
        Filter(); popup.Loaded += (_, _) => input.Focus(); popup.ShowDialog();
    }
}
