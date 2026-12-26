partial class Studio
{
    void BodyInspector(Rect3D size, double volume)
    {
        var heading = Label(properties, "◈   " + BodyName(active) + "    /    mm", true); heading.FontSize = 14;
        void Property(string name, string value, string color = null)
        {
            var row = new DockPanel { Margin = new Thickness(12, 2, 12, 2) };
            row.Children.Add(new TextBlock { Text = name, Foreground = color == null ? Muted : B(color), FontWeight = FontWeights.SemiBold });
            row.Children.Add(new TextBlock { Text = value, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ink });
            properties.Children.Add(row);
        }
        Property("X", size.SizeX.ToString("0.###"), dark ? "#FF9B8C" : "#B34234");
        Property("Y", size.SizeY.ToString("0.###"), dark ? "#8FE0B2" : "#258056");
        Property("Z", size.SizeZ.ToString("0.###"), dark ? "#77C7FF" : "#136FAF");
        Property(L("Обем", "Volume"), $"{volume:0.###} mm³");
        properties.Children.Add(new Border { Background = Line, Height = 1, Margin = new Thickness(10, 9, 10, 3) });
        if (active >= 0 && active < design.Keys.Length && int.TryParse(design.Keys[active].Split('.')[0], out int owner) && owner >= 0 && owner < design.Steps.Length && design.Steps[owner].Metal != null)
            Btn(properties, L("Редактирай · ", "Edit · ") + Tr(design.Steps[owner].Op), () => ParametersDialog(owner), true);
        if (design.Cam != null) Btn(properties, L("CAM · Настройка", "CAM · Setup"), OpenCam, true);
        if (design.Parts.Length > 0) Btn(properties, L("Сглобка · ", "Assembly · ") + design.Parts.Length + L(" компонента", " components"), OpenAssembly, true);
        if (design.Variables.Length == 0)
        {
            Btn(properties, "ƒx   " + Tr("Parameters"), () => ParametersDialog());
            return;
        }
        var variants = design.Variants;
        if (variants.Length > 0)
        {
            var list = Combo(L("Вариант", "Variant"), [L("Текущи размери", "Current dimensions"), .. variants.Select(v => v.Name).ToArray()]);
            list.SelectionChanged += (_, _) =>
            {
                int i = list.SelectedIndex - 1; if (i < 0 || busy) return;
                Guard(() => Regenerate(design with { Variables = variants[i].Variables }, doc));
            };
        }
        var direct = design.Variables.Where(v => double.TryParse(v.Formula.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _)).Take(4).ToList();
        if (direct.Count == 0) return;
        Label(properties, L("Бърза редакция", "Quick edit"), true);
        var inputs = direct.Select(v => Field(v.Name + "  " + (v.Unit == "1" ? "" : v.Unit), new Parameters(design.Variables).Display(v))).ToArray();
        for (int i = 0; i < inputs.Length; i++) inputs[i].ToolTip = direct[i].Note;
        apply = () =>
        {
            var vars = design.Variables.Select(v => direct.IndexOf(v) is int i && i >= 0 ? v with { Formula = inputs[i].Text.Trim() } : v).ToArray();
            Regenerate(design with { Variables = vars }, doc);
        };
        Btn(properties, L("Преизчисли   ↵", "Rebuild   ↵"), apply, true);
    }
}



