partial class Studio
{
    string RelName(string k) => k switch
    {
        "Fix" => L("Фиксиране", "Fix"),
        "Parallel" => L("Успоредност", "Parallel"),
        "Perpendicular" => L("Перпендикулярност", "Perpendicular"),
        "Collinear" => L("Колинеарност", "Collinear"),
        "Coincident" => L("Съвпадение", "Coincident"),
        "Concentric" => L("Концентричност", "Concentric"),
        "Tangent" => L("Допиране", "Tangent"),
        "Equal" => L("Равенство", "Equal"),
        "Midpoint" => L("Средна точка", "Midpoint"),
        "Symmetry" => L("Симетрия", "Symmetry"),
        "Distance" => L("Разстояние", "Distance"),
        "Angle" => L("Ъгъл", "Angle"),
        _ => k
    };
    void RelationsPanel()
    {
        int a = selected;
        void Set(Relation[] rules)
        {
            var next = Constraints.Solve(doc with { Relations = rules }, new Parameters(design.Variables));
            Commit(next, a);
        }
        Label(properties, L("ЗАВИСИМОСТИ", "CONSTRAINTS"), true);
        if (a >= 0)
        {
            string Desc(int i) => $"{i + 1}   ·   " + Kind(doc.Items[i].Type);
            Label(properties, Desc(a), true);
            var shape = doc.Items[a];
            int[] others = Enumerable.Range(0, doc.Items.Length).Where(j => j != a).ToArray();
            var options = new List<string> { "Fix" };
            if (others.Length > 0)
            {
                options.AddRange(["Coincident", "Distance", "Midpoint", "Symmetry", "Equal"]);
                if (shape.Type == ShapeType.Line) options.AddRange(["Parallel", "Perpendicular", "Collinear", "Angle"]);
                if (shape.Type == ShapeType.Circle) options.AddRange(["Concentric", "Tangent"]);
            }
            var control = Combo(L("Тип", "Type"), options.Select(RelName).ToArray());
            int count = properties.Children.Count;
            void Fields()
            {
                count = properties.Children.IndexOf(control) + 1;
                if (properties.Children.Count > count) properties.Children.RemoveRange(count, properties.Children.Count - count);
                string kind = options[control.SelectedIndex];
                bool fixedItem = kind == "Fix";
                var second = others.Where(i => kind switch
                {
                    "Equal" => doc.Items[i].Type == shape.Type,
                    "Parallel" or "Perpendicular" or "Collinear" or "Midpoint" or "Angle" => doc.Items[i].Type == ShapeType.Line,
                    "Tangent" => doc.Items[i].Type is ShapeType.Circle or ShapeType.Line,
                    "Concentric" => doc.Items[i].Type == ShapeType.Circle,
                    _ => true
                }).ToArray();
                var axes = others.Where(j => doc.Items[j].Type == ShapeType.Line).ToArray();
                if (!fixedItem && (second.Length == 0 || kind == "Symmetry" && axes.Length == 0))
                {
                    Label(properties, L("Няма подходящ втори обект.", "No compatible reference.")); return;
                }
                var b = fixedItem ? null : Combo(L("Втори обект", "Reference"), second.Select(Desc).ToArray());
                var point = kind is "Coincident" or "Distance" or "Symmetry" or "Midpoint";
                var ends = !point ? null : Combo(L("Точки (A = начало)", "Points (A = start)"), kind == "Midpoint" ? ["A", "B"] : ["A → A", "B → A", "A → B", "B → B"]);
                var axis = kind != "Symmetry" ? null : Combo(L("Ос", "Axis"), axes.Select(Desc).ToArray());
                var expr = kind is "Distance" or "Angle" ? Field(kind == "Angle" ? "deg" : "mm", kind == "Angle" ? 90 : 20) : null;
                Btn(properties, L("＋   Добави", "＋   Add"), () =>
                {
                    int j = fixedItem ? -1 : second[b.SelectedIndex]; int k = axis == null ? -1 : axes[axis.SelectedIndex];
                    if (k >= 0 && k == j) throw new InvalidDataException(L("Изберете друга ос.", "Choose another axis."));
                    var rel = new Relation(kind, a, j, k, ends?.SelectedIndex ?? 0, expr?.Text, shape.A, shape.B);
                    if (!doc.Relations.Contains(rel)) Set([.. doc.Relations, rel]);
                }, true);
            }
            // Dynamic controls live at the bottom of the inspector.
            control.SelectionChanged += (_, _) => Fields();
            Fields();
        }
        else Label(properties, L("Изберете обект в скицата.", "Select a sketch object."));
        var list = new StackPanel();
        foreach (var rel in doc.Relations)
        {
            var r = rel;
            string ids = string.Join(", ", new[] { r.A, r.B, r.C }.Where(i => i >= 0).Select(i => i + 1));
            Btn(list, "×   " + RelName(r.Kind) + "   " + ids, () => Set(doc.Relations.Where(t => t != r).ToArray()));
        }
        list.Children.Add(new Border { Height = 1, Background = Line });
        Btn(list, L("Готово", "Done"), () => Command(""));
        properties.Children.Insert(2, list);
    }
}


