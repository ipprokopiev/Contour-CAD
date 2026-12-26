partial class Studio
{
    TextBox Field(string text, double value)
    {
        var row = new DockPanel { Margin = new Thickness(10, 4, 10, 4) };
        properties.Children.Add(row);
        row.Children.Add(new TextBlock { Text = text, Width = 91, VerticalAlignment = VerticalAlignment.Center, Foreground = Ink });
        var input = new TextBox { Text = value.ToString("R"), Padding = new Thickness(5, 4, 3, 4), BorderBrush = FieldLine };
        Accessible(input,text); input.ToolTip = L("Израз или стойност. =25 фиксира размер. Ctrl+P отваря параметрите.", "Expression or value. =25 locks a dimension. Ctrl+P opens parameters.");
        input.TextChanged += (_, _) => input.BorderBrush = Dimensions.Link(input.Text) != null ? B("#148A96") : FieldLine;
        input.GotKeyboardFocus += (_, _) => input.SelectAll(); row.Children.Add(input); return input;
    }
    double Num(TextBox t)
    {
        return new Parameters(design.Variables).Value(t.Text);
    }
    internal TextBox primary, secondary;
    public void Dimension(int i, bool second)
    {
        SelectItem(i);
        var field = second && secondary?.IsEnabled == true ? secondary : primary;
        field.BringIntoView(); field.Focus(); field.SelectAll();
    }
    void EditFields()
    {
        var e = doc.Items[selected];
        Label(properties, Kind(e.Type) + "   " + (selected + 1) + "    /    mm", true);
        var axes = doc.Axes;
        var x = Field(axes[0] + "₁", e.A.X); var y = Field(axes[1] + "₁", e.A.Y);
        var line = e.Type == ShapeType.Line;
        var circle = e.Type == ShapeType.Circle;
        var w = Field(line ? "Δ " + axes[0] : circle ? L("Диаметър", "Diameter") : L("Ширина", "Width"),
            line ? e.Delta.X : circle ? e.Radius * 2 : Math.Abs(e.Delta.X));
        var h = circle ? null : Field(line ? "Δ " + axes[1] : L("Височина", "Height"), line ? e.Delta.Y : Math.Abs(e.Delta.Y));
        if (e.Links is Dimensions links)
        {
            x.Text = links.X ?? x.Text; y.Text = links.Y ?? y.Text; w.Text = links.Width ?? w.Text;
            if (h != null) h.Text = links.Height ?? h.Text;
        }
        primary = w; secondary = h;
        TextBox length = null;
        if (line)
        {
            length = Field(L("Дължина", "Length"), e.Radius); primary = length; length.Text = e.Links?.Length ?? length.Text;
        }
        Rule[] rules = line ? [Rule.Free, Rule.Horizontal, Rule.Vertical] : [Rule.Free, Rule.Square];
        var combo = new ComboBox { Margin = new Thickness(10, 4, 10, 6), Padding = new Thickness(6) };
        if (!circle)
        {
            Accessible(combo, L("Зависимост", "Constraint")); Label(properties, L("Зависимост", "Constraint"), true);
            foreach (var r in rules) combo.Items.Add(r switch
            {
                Rule.Horizontal => L("Хоризонтална", "Horizontal"),
                Rule.Vertical => L("Вертикална", "Vertical"),
                Rule.Square => L("Квадрат", "Square"),
                _ => L("Свободна", "Free")
            });
            combo.SelectionChanged += (_, _) =>
            {
                w.IsEnabled = rules[combo.SelectedIndex] != Rule.Vertical;
                h.IsEnabled = rules[combo.SelectedIndex] is not (Rule.Horizontal or Rule.Square);
            };
            combo.SelectedIndex = Array.IndexOf(rules, e.Constraint); properties.Children.Add(combo);
        }
        bool resize = false;
        if (line)
        {
            length.TextChanged += (_, _) =>
            {
                if (resize) return;
                resize = true;
                try
                {
                    double value = Num(length);
                    if (value <= 0) return;
                    var direction = e.Delta / e.Radius;
                    if (!w.IsEnabled) direction = new Vector(0, Math.CopySign(1, e.Delta.Y));
                    if (!h.IsEnabled) direction = new Vector(Math.CopySign(1, e.Delta.X), 0);
                    w.Text = (direction.X * value).ToString("R");
                    h.Text = (direction.Y * value).ToString("R");
                }
                catch (Exception) { }
                finally { resize = false; }
            };
            void Sync()
            {
                if (resize) return;
                resize = true;
                try { length.Text = new Vector(w.IsEnabled ? Num(w) : 0, h.IsEnabled ? Num(h) : 0).Length.ToString("R"); }
                catch (Exception) { length.Text = ""; }
                finally { resize = false; }
            }
            w.TextChanged += (_, _) => Sync(); h.TextChanged += (_, _) => Sync();
            combo.SelectionChanged += (_, _) => Sync();
        }
        apply = () =>
        {
            if (line)
            {
                try { if (Num(length) <= 0) throw new InvalidDataException(); }
                catch (InvalidDataException) { Warn(); return; }
            }
            try
            {
                var a = new Point(Num(x), Num(y));
                var rule = circle ? Rule.Free : rules[combo.SelectedIndex];
                double u = w.IsEnabled ? Num(w) : 0, v = h != null && h.IsEnabled ? Num(h) : 0;
                if (!line && (u <= 0 || (!circle && rule == Rule.Free && v <= 0))) throw new InvalidDataException();
                var delta = line ? new Vector(u, v) : circle ? e.Delta * (u / (2 * e.Radius)) :
                    new Vector(Math.CopySign(u, e.Delta.X), Math.CopySign(rule == Rule.Square ? u : v, e.Delta.Y));
                string Bind(TextBox field) => field?.IsEnabled == true ? Dimensions.Link(field.Text) : null;
                var dim = new Dimensions(Bind(x), Bind(y), Bind(w), Bind(h), Bind(length));
                UpdateItem(new Entity(e.Type, a, a + delta, rule) { Links = dim.Any ? dim : null });
            }
            catch (InvalidDataException) { Warn(); }
        };
        Btn(properties, L("Приложи   ↵", "Apply   ↵"), apply, true);
        Btn(properties, L("Изтрий", "Delete"), Delete);
        Label(properties, L("Щракнете върху размер в скицата или натиснете D.", "Click a dimension in the sketch or press D."));
        Label(properties, L("Потвърдете с Enter преди смяна на избора.", "Press Enter before changing selection."));
    }
}
