using System.Windows.Controls.Primitives;
partial class Studio
{
    internal Window ParameterWindow(int focus = -1)
    {
        var win = new Window
        {
            Title = L("Параметри на модела", "Model parameters") + "   •   Contour CAD",
            Width = Math.Min(990, SystemParameters.WorkArea.Width),
            Height = Math.Min(735, SystemParameters.WorkArea.Height),
            MinWidth = 760,
            MinHeight = 470,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paper,
            ShowInTaskbar = false,
            FontSize = 13
        };
        StyleWindow(win);
        var layout = new DockPanel { Background = Paper }; win.Content = layout;
        var variants = new List<Variant>(design.Variants);
        var title = new DockPanel { Background = Paper, LastChildFill = true };
        void Put(UIElement el, Dock side) { DockPanel.SetDock(el, side); layout.Children.Add(el); }
        Put(title, Dock.Top);
        var msg = new TextBlock { Foreground = Ink, Text = L("ƒx    Параметри", "ƒx    Parameters"), FontWeight = FontWeights.SemiBold, FontSize = 18, Margin = new Thickness(16, 12, 16, 12) };
        title.Children.Add(msg);
        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Background = Soft, Margin = new Thickness(0, 0, 0, 4) };
        Put(toolbar, Dock.Top);
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(10) };
        Put(bottom, Dock.Bottom);
        var feedback = new TextBlock { Margin = new Thickness(16, 7, 16, 4), TextWrapping = TextWrapping.Wrap, MaxHeight = 80 };
        Put(feedback, Dock.Bottom);
        var guide = new TextBlock
        {
            Foreground = Muted,
            Text = L("Пример    W = 120 mm      ·      W / 2 - 5 mm      ·      max(W; 80 mm)      ·      sin(30 deg)      ·      1 = без единица",
            "Example    W = 120 mm      ·      W / 2 - 5 mm      ·      max(W; 80 mm)      ·      sin(30 deg)      ·      1 = unitless"),
            Margin = new Thickness(16, 6, 16, 2)
        };
        Put(guide, Dock.Bottom);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(10, 0, 10, 0) };
        layout.Children.Add(scroll);
        var rows = new StackPanel(); scroll.Content = rows;
        var user = new StackPanel(); var variables = new List<(Grid row, TextBox name, ComboBox unit, TextBox expr, TextBlock result, TextBox note)>();
        var formulas = new List<(TextBox input, TextBlock display, string unit, Action<string> assign)>();
        var operations = design.Steps.Select(f => f with { Args = f.Args.ToArray() }).ToArray();
        var sources = operations.Where(f => f.Sketch != null).Select(f => f.Sketch).Append(doc)
            .GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Last() with { Items = g.Last().Items.ToArray() });
        var initial = sources.ToDictionary(p => p.Key, p => p.Value.Items.ToArray());
        FrameworkElement focusRow = null;
        TextBlock Text(string text, bool bold = false) => new()
        {
            Text = text,
            Foreground = Ink,
            Margin = new Thickness(8, 7, 6, 6),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = text
        };
        TextBox Input(string text) => new() { Text = text, Foreground = Ink, Background = Paper, CaretBrush = Ink, Padding = new Thickness(6, 5, 4, 5), Margin = new Thickness(2), BorderBrush = Line };
        Grid Row(Panel panel, params FrameworkElement[] cells)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 1) };
            double[] widths = [164, 86, 252, 116, 194, 44];
            for (int i = 0; i < cells.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]), MinWidth = widths[i] });
                Grid.SetColumn(cells[i], i); grid.Children.Add(cells[i]);
            }
            panel.Children.Add(grid); return grid;
        }
        FrameworkElement Header(string name)
        {
            var text = Text(name, true); text.Foreground = dark ? B("#85D2FF") : B("#08699F");
            var border = new Border { Child = text, Background = Selected, Margin = new Thickness(0, 7, 0, 3) };
            rows.Children.Add(border); return border;
        }
        Row(rows, Text(L("Име", "Name"), true), Text(L("Единица", "Unit"), true), Text(L("Израз", "Expression"), true), Text(L("Стойност", "Value"), true), Text(L("Бележка", "Note"), true), Text("")).Background = Soft;
        Header(L("ПОТРЕБИТЕЛСКИ ПАРАМЕТРИ", "USER PARAMETERS")); rows.Children.Add(user);
        void Validate(bool submit)
        {
            try
            {
                var vars = variables.Select(v => new Variable(v.name.Text.Trim(), v.unit.SelectedItem.ToString(), v.expr.Text.Trim(), v.note.Text)).ToArray();
                var env = new Parameters(vars);
                foreach (var v in variables) v.result.Foreground = Ink;
                foreach (var v in variables) v.result.Text = env.Display(vars[variables.IndexOf(v)]).ToString("G9");
                if (submit) foreach (var id in sources.Keys.ToArray()) sources[id] = sources[id] with { Items = initial[id].ToArray() };
                foreach (var (input, label, unit, assign) in formulas)
                {
                    try
                    {
                        var value = env.Value(input.Text, unit); label.Text = value.ToString("G9"); label.Foreground = Ink;
                        if (submit) assign(input.Text.Trim());
                    }
                    catch { label.Text = "!"; label.Foreground = Brushes.IndianRed; throw; }
                }
                feedback.Foreground = dark ? B("#6DDACA") : B("#127866");
                feedback.Text = L("Изразите са валидни. Геометрията се проверява при прилагане.", "Expressions are valid. Geometry is checked on apply.");
                if (!submit) return;
                foreach (var id in sources.Keys.ToArray()) sources[id] = Constraints.Solve(sources[id], env);
                var next = design with { Variables = vars, Variants = variants.ToArray(), Steps = operations.Select(f => f.Sketch == null ? f : f with { Sketch = sources[f.Sketch.Id] }).ToArray() };
                Regenerate(next, sources[doc.Id], !model);
                win.Close();
            }
            catch (Exception e)
            {
                foreach (var v in variables) { v.result.Text = "—"; v.result.Foreground = Muted; }
                feedback.Foreground = dark ? B("#FF9286") : B("#AD342B");
                feedback.Text = e.Message;
            }
        }
        void Add(Variable v, bool focusNew = false)
        {
            var key = Input(v.Name); var unit = new ComboBox { ItemsSource = new[] { "mm", "cm", "m", "in", "deg", "rad", "1" }, SelectedItem = v.Unit, Margin = new Thickness(2), Padding = new Thickness(6, 4, 4, 4) };
            var expr = Input(v.Formula); var result = Text(""); var note = Input(v.Note);
            var remove = new Button { Content = "×", ToolTip = L("Премахни параметъра", "Remove parameter"), FontSize = 16, Foreground = Ink, Margin = new Thickness(3), BorderThickness = new Thickness(0), Background = Soft };
            var row = Row(user, key, unit, expr, result, note, remove);
            variables.Add((row, key, unit, expr, result, note));
            remove.Click += (_, _) => { variables.RemoveAll(v => v.row == row); user.Children.Remove(row); Validate(false); };
            key.TextChanged += (_, _) => Validate(false); expr.TextChanged += (_, _) => Validate(false); unit.SelectionChanged += (_, _) => Validate(false);
            if (focusNew) { key.Focus(); key.SelectAll(); scroll.ScrollToTop(); Validate(false); }
        }
        foreach (var v in design.Variables) Add(v);
        Btn(toolbar, L("＋   Добави параметър", "＋   Add parameter"), () =>
        {
            int i = 1; while (variables.Any(v => v.name.Text == "p" + i)) i++; Add(new("p" + i, "mm", "10"), true);
        }, true);
        Btn(toolbar, L("Провери", "Check"), () => Validate(false));
        var choice = new ComboBox { IsEditable = true, Width = 162, Margin = new Thickness(10, 4, 4, 4), Padding = new Thickness(5), ToolTip = L("Име на вариант", "Variant name") };
        Accessible(choice, L("Име на вариант", "Variant name"));
        void Options(string text) { choice.ItemsSource = variants.Select(v => v.Name).ToArray(); choice.Text = text; }
        Options(variants.FirstOrDefault()?.Name ?? L("Вариант 1", "Variant 1")); toolbar.Children.Add(choice);
        Btn(toolbar, L("Запази вариант", "Store variant"), () =>
        {
            try
            {
                var id = choice.Text.Trim();
                if (id.Length < 1 || id.Length > 64) throw new FormatException(L("Име на вариант", "Variant name"));
                var vars = variables.Select(v => new Variable(v.name.Text.Trim(), v.unit.SelectedItem.ToString(), v.expr.Text.Trim(), v.note.Text)).ToArray();
                _ = new Parameters(vars);
                int i = variants.FindIndex(v => v.Name == id);
                if (i < 0) variants.Add(new(id, vars)); else variants[i] = new(id, vars);
                Options(id); feedback.Text = L("Натиснете „Приложи и преизчисли“, за да запазите варианта.", "Apply and rebuild to keep this variant.");
            }
            catch (Exception ex) { feedback.Text = ex.Message; }
        });
        Btn(toolbar, L("Зареди", "Load"), () =>
        {
            var v = variants.FirstOrDefault(v => v.Name == choice.Text); if (v == null) return;
            variables.Clear(); user.Children.Clear(); foreach (var item in v.Variables) Add(item); Validate(false);
        });
        Btn(toolbar, L("Премахни", "Remove"), () => { variants.RemoveAll(v => v.Name == choice.Text); Options(variants.FirstOrDefault()?.Name ?? ""); });
        void Formula(string title, string unit, string original, string note, Action<string> assign)
        {
            var input = Input(original); var result = Text("");
            Row(rows, Text(title), Text(unit), input, result, Text(note), Text(""));
            formulas.Add((input, result, unit, assign)); input.TextChanged += (_, _) => Validate(false);
        }
        int sketchNumber = 0;
        foreach (var (id, sketch) in sources)
        {
            if (sketch.Items.Length == 0) continue;
            Header(L("СКИЦА ", "SKETCH ") + (++sketchNumber) + "   /   " + sketch.Axes);
            for (int j = 0; j < sketch.Items.Length; j++)
            {
                int i = j; var e = initial[id][i]; var d = e.Links ?? new Dimensions();
                void Dim(string title, string value, double fallback, Func<Dimensions, string, Dimensions> change)
                {
                    string original = value ?? fallback.ToString("R", CultureInfo.InvariantCulture);
                    Formula($"{i + 1}   {title}", "mm", original, Kind(e.Type), text =>
                    {
                        var item = sources[id].Items[i];
                        var bind = change(item.Links ?? new Dimensions(), text == original ? value : text);
                        sources[id].Items[i] = item with { Links = bind.Any ? bind : null };
                    });
                }
                Dim(sketch.Axes[0] + "₁", d.X, e.A.X, (v, t) => v with { X = t });
                Dim(sketch.Axes[1] + "₁", d.Y, e.A.Y, (v, t) => v with { Y = t });
                if (e.Type == ShapeType.Circle) Dim("Ø", d.Width, 2 * e.Radius, (v, t) => v with { Width = t });
                if (e.Type == ShapeType.Rectangle)
                {
                    Dim(L("Ширина", "Width"), d.Width, Math.Abs(e.Delta.X), (v, t) => v with { Width = t });
                    if (e.Constraint != Rule.Square) Dim(L("Височина", "Height"), d.Height, Math.Abs(e.Delta.Y), (v, t) => v with { Height = t });
                }
                if (e.Type == ShapeType.Line)
                {
                    Dim(L("Дължина", "Length"), d.Length, e.Radius, (v, t) => v with { Length = t });
                    if (d.Width != null) Dim("Δ X", d.Width, e.Delta.X, (v, t) => v with { Width = t });
                    if (d.Height != null) Dim("Δ Y", d.Height, e.Delta.Y, (v, t) => v with { Height = t });
                }
            }
        }
        for (int i = 0; i < operations.Length; i++)
        {
            var f = operations[i]; var labels = Names(f); if (labels.Length == 0) continue;
            var header = Header($"#{i + 1}    " + Tr(f.Op));
            if (focus == i) focusRow = header;
            for (int j = 0; j < labels.Length; j++)
            {
                int index = j; string label = labels[j]; Formula(label, ArgUnit(label), f.Args[j], Tr(f.Op), value => f.Args[index] = value);
            }
        }
        Btn(bottom, L("Отказ", "Cancel"), win.Close).IsCancel = true;
        Btn(bottom, L("Приложи и преизчисли", "Apply and rebuild"), () => Validate(true), true);
        win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; Validate(true); } };
        win.Loaded += (_, _) => focusRow?.BringIntoView();
        Validate(false); return win;
    }
    void ParametersDialog(int index = -1)
    {
        if (index >= 0 && index < design.Steps.Length && design.Steps[index].Metal != null) { OpenMetal(design.Steps[index].Op == "FrameMetal", index); return; }
        var win = ParameterWindow(index); win.Owner = this; win.ShowDialog();
    }
}
