partial class Studio
{
    string Tr(string op) => op switch
    {
        "Print" => L("3D печат", "3D print"),
        "CAM" => L("CAM · Производство", "CAM · Manufacture"),
        "SheetMetal" => L("Ламарина", "Sheet metal"),
        "FrameMetal" => L("Рамка", "Frame"),
        "Revolve" => L("Завъртане", "Revolve"),
        "Sweep" => L("По път", "Sweep"),
        "Loft" => L("По сечения", "Loft"),
        "Shell" => L("Кухина", "Shell"),
        "Mirror" => L("Огледало", "Mirror"),
        "Rectangular" => L("Линеен масив", "Rectangular"),
        "Circular" => L("Кръгов масив", "Circular"),
        "Thread" => L("Резба", "Thread"),
        "FaceSketch" => L("Скица на стена", "Face sketch"),
        "Drawing" => L("Чертеж", "Drawing"),
        "Assembly" => L("Сглобка", "Assembly"),
        "Suppress" => L("Активност", "Suppression"),
        "Reorder" => L("Ред на операциите", "Reorder"),
        "Parameters" => L("Параметри", "Parameters"),
        "Constraints" => L("Зависимости", "Constraints"),
        "ExtrudeJoin" => L("Изтегляне +", "Extrude join"),
        "ExtrudeCut" => L("Изтегляне −", "Extrude cut"),
        "ExtrudeIntersect" => L("Изтегляне ∩", "Extrude intersect"),
        "Extrude" => L("Изтегляне", "Extrude"),
        "Cut" => L("Изрязване", "Cut"),
        "Join" => L("Обединение", "Join"),
        "Intersect" => L("Сечение", "Intersect"),
        "Hole" => L("Отвор", "Hole"),
        "Fillet" => L("Закръгляне", "Fillet"),
        "Chamfer" => L("Фаска", "Chamfer"),
        "Import" => L("Внос STEP", "Import STEP"),
        "Sketch" => L("Скица", "Sketch"),
        "Edit" => L("Промяна", "Edit"),
        "Delete" or "Remove" => L("Изтриване", "Delete"),
        "Start" => L("Начало", "Start"),
        _ => L("Тяло", "Body")
    };
    string BodyName(int i) => Tr("Body") + " " + (i + 1);
    void Activate(int index)
    {
        picked = -1; active = index; hidden.Remove(index); edges.Clear(); command = ""; ShowScene(!model);
    }
    void Toggle(int i)
    {
        picked = -1; if (!hidden.Add(i)) hidden.Remove(i);
        if (hidden.Count == bodies.Length) hidden.Remove(i);
        if (hidden.Contains(active)) active = Enumerable.Range(0, bodies.Length).First(x => !hidden.Contains(x));
        edges.Clear(); command = ""; ShowScene(true);
    }
    internal void Command(string op)
    {
        if (!model) board.Reset();
        if (op == "FaceSketch" && Picked?.Kind == "plane") { FaceSketch(); return; }
        command = op; extras = false; Refresh(); inspector.ScrollToTop();
    }
    ComboBox Combo(string title, string[] values, int chosen = 0)
    {
        Label(properties, title);
        var c = new ComboBox { ItemsSource = values, SelectedIndex = chosen, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(10, 2, 10, 5) };
        properties.Children.Add(c); return c;
    }
    void PanelTools()
    {
        if (command == "") { Details(); return; }
        string op = command;
        Label(properties, Tr(op).ToUpperInvariant() + "    /    mm", true);
        var target = active;
        if (Advanced(op, target)) { }
        else if (op == "Extrude")
        {
            var h = Field(L("Дължина", "Distance"), doc.Height);
            var offset = Field(L("Начало", "Offset"), 0);
            string[] modes = bodies.Length == 0 ? ["Extrude"] : ["Extrude", "Cut", "Join", "Intersect"];
            var mode = Combo(L("Операция", "Operation"), modes.Select(m => m == "Extrude" ? L("Ново тяло", "New body") : Tr(m)).ToArray());
            var dest = bodies.Length == 0 ? null : Combo(L("Цел за комбиниране", "Combine target"), Enumerable.Range(0, bodies.Length).Select(BodyName).ToArray(), active);
            Label(properties, L("Отрицателна дължина обръща посоката. Началото е отместване от равнината.", "Negative distance reverses direction. Offset sets the start from the plane."));
            apply = () =>
            {
                double distance = Num(h), start = Num(offset); int i = selected;
                var kind = modes[mode.SelectedIndex]; int at = dest?.SelectedIndex ?? -1;
                int[] targets = kind == "Extrude" ? [] : [at];
                Record(kind == "Extrude" ? kind : "Extrude" + kind, [h.Text, offset.Text], [i], targets, targets, doc with { Height = Math.Abs(distance), Profile = i });
            };
        }
        else if (op == "Hole")
        {
            var plane = Combo(L("Равнина на центъра", "Center plane"), ["XY", "XZ", "YZ"], (int)doc.Plane);
            var x = Field("X", 0); var y = Field("Y", 0);
            void Axes()
            {
                var a = plane.SelectedItem.ToString();
                ((TextBlock)((Panel)x.Parent).Children[0]).Text = a[0].ToString();
                ((TextBlock)((Panel)y.Parent).Children[0]).Text = a[1].ToString();
            }
            plane.SelectionChanged += (_, _) => Axes(); Axes();
            var d = Field(L("Диаметър", "Diameter"), 10);
            HoleSizes(d);
            Label(properties, L("Проходен отвор през ", "Through hole in ") + BodyName(target));
            apply = () =>
            {
                double u = Num(x), v = Num(y), diameter = Num(d); var p = (Plane)plane.SelectedIndex;
                Record(op, [x.Text, y.Text, d.Text], [(int)p], [target], [target]);
            };
        }
        else if (op is "Fillet" or "Chamfer")
        {
            Label(properties, L("Изберете ръб с клик. Ctrl добавя ръбове.", "Click an edge. Ctrl adds edges."));
            var size = Field(op == "Fillet" ? L("Радиус", "Radius") : L("Размер", "Distance"), edgeSize);
            size.TextChanged += (_, _) => { try { edgeSize = Num(size); } catch { } };
            Label(properties, L("Избрани ръбове: ", "Selected edges: ") + string.Join(", ", edges.Select(i => i + 1)));
            Btn(properties, L("Всички ръбове", "All edges"), () =>
            {
                edges.Clear();
                for (int i = 0; i < bodies[target].Edges.Length; i++) if (bodies[target].Edges[i].Length > 0) edges.Add(i);
                ShowScene(false);
            });
            Btn(properties, L("Изчисти избора", "Clear selection"), () => { edges.Clear(); ShowScene(false); });
            apply = () =>
            {
                double value = Num(size); int[] ids = edges.ToArray();
                Record(op, [size.Text], ids, [target], [target]);
            };
        }
        else
        {
            int[] others = Enumerable.Range(0, bodies.Length).Where(i => i != active).ToArray();
            Label(properties, L("Цел: ", "Target: ") + BodyName(target));
            var other = Combo(L("Инструмент", "Tool body"), others.Select(BodyName).ToArray());
            var keep = new CheckBox { Content = L("Запази инструмента", "Keep tool"), Foreground = Ink, Margin = new Thickness(11) };
            properties.Children.Add(keep);
            apply = () =>
            {
                int j = others[other.SelectedIndex]; bool preserve = keep.IsChecked == true;
                Record(op, [], [], [target, j], preserve ? [target] : [target, j]);
            };
        }
        Btn(properties, L("Приложи", "Apply"), apply, true);
        Btn(properties, L("Отказ", "Cancel"), () => Command(""));
    }
    double edgeSize = 2;
    void Details()
    {
        var part = bodies[active]; var bb = part.Bounds; var box = new Rect3D(bb[0], bb[1], bb[2], bb[3] - bb[0], bb[4] - bb[1], bb[5] - bb[2]);
        BodyInspector(box, part.Volume);
        if (Picked != null)
        {
            Label(properties, FaceTitle(), true);
            if (Picked.Kind == "plane") Btn(properties, Tr("FaceSketch"), FaceSketch, true);
            if (Picked.Kind == "cylinder") Btn(properties, Tr("Thread"), () => Command("Thread"), true);
        }
        Label(properties, L("Избрани ръбове", "Selected edges") + "    " + edges.Count + " / " + part.Edges.Length, true);
        if (design.Variables.Length == 0) Label(properties, L("Ctrl добавя ръбове. Десен бутон отваря менюто.", "Ctrl adds edges. Right-click for commands."));
        Btn(properties, L("Износ на тялото STL", "Export body STL"), () => Export(false));
        Btn(properties, L("Изтрий тялото", "Delete body"), () => Record("Remove", [], [], [], [active]));
    }
}











