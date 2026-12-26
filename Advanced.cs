partial class Studio
{
    // Medium clearance and pilot diameters. Reference in Readme-BG.txt.
    static readonly (int size, double pitch, double clearance, double pilot)[] metric = [
        (3,.5,3.4,2.5),(4,.7,4.5,3.3),(5,.8,5.5,4.2),(6,1,6.6,5),(8,1.25,9,6.75),(10,1.5,11,8.5),(12,1.75,14,10.2)];
    void HoleSizes(TextBox d)
    {
        var choices = new List<string> { L("По размер", "Custom") };
        foreach (var m in metric)
        {
            choices.Add($"M{m.size}  ·  Ø{m.clearance}  " + L("свободен", "clearance"));
            choices.Add($"M{m.size}  ·  Ø{m.pilot}  " + L("за резба", "pilot"));
        }
        var c = Combo(L("Метрични отвори", "Metric holes"), choices.ToArray());
        c.SelectionChanged += (_, _) =>
        {
            int k = c.SelectedIndex - 1; d.IsEnabled = k < 0;
            if (k >= 0) { var m = metric[k / 2]; d.Text = (k % 2 == 0 ? m.clearance : m.pilot).ToString(); }
        };
    }
    static double[] XYZ(Point3D p) => [p.X, p.Y, p.Z];
    static double[] Axis(Vector3D p) => [p.X, p.Y, p.Z];
    static double[] Unit(int i) => [i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0];
    internal static object Section(Sketch s, int i, double h)
    {
        var loop = s.Outline(i);
        if (loop.Length < 3) throw new InvalidDataException("profile");
        var e = s.Items[i];
        return new
        {
            points = loop.Select(p => XYZ(s.World(p, h))).ToArray(),
            center = XYZ(s.World(e.A, h)),
            normal = Axis(s.World(new(), 1) - s.World(new(), 0)),
            radius = e.Type == ShapeType.Circle ? e.Radius : 0
        };
    }
    int Count(TextBox field)
    {
        double n = new Parameters(design.Variables).Value(field.Text, "1"); if (n < 1 || n > 100 || n != Math.Floor(n)) throw new InvalidDataException("limit");
        return (int)n;
    }

    bool Advanced(string op, int target)
    {
        if (op == "FaceSketch")
        {
            Label(properties, L("Изберете равнинна стена. Новата скица започва в центъра на нейните габарити. Предишната остава в историята.", "Pick a flat face. The new sketch starts at the center of its bounds. The previous sketch remains in history."));
            apply = FaceSketch; return true;
        }
        if (op is "Revolve" or "Loft" or "Sweep")
        {
            var i = selected;
            if (i < 0) throw new InvalidDataException("profile");
            var axes = doc.Axes; var first = doc.Items[i];
            Label(properties, L("Профил   ", "Profile   ") + Kind(first.Type) + " " + (i + 1), true);
            if (op == "Revolve")
            {
                var dir = Combo(L("Ос в скицата", "Sketch axis"), [axes[0].ToString(), axes[1].ToString()], 1);
                var offset = Field(L("Отместване", "Offset"), 0);
                var angle = Field(L("Ъгъл °", "Angle °"), 360);
                Label(properties, L("Отместването е по другата ос. Профилът не трябва да пресича оста на въртене.", "Offset along the other axis. The profile must not cross the rotation axis."));
                apply = () =>
                {
                    bool x = dir.SelectedIndex == 0; double d = Num(offset);
                    var a = doc.World(x ? new Point(0, d) : new Point(d, 0), 0);
                    var b = doc.World(x ? new Point(1, d) : new Point(d, 1), 0);
                    var loop = doc.Outline(i);
                    if (loop.Length < 3 || loop.Min(p => x ? p.Y : p.X) < d && loop.Max(p => x ? p.Y : p.X) > d) throw new InvalidDataException("profile");
                    Record(op, [offset.Text, angle.Text], [i, dir.SelectedIndex], [], [], doc with { Profile = i });
                };
            }
            else if (op == "Loft")
            {
                var profiles = Enumerable.Range(0, doc.Items.Length).Where(k => k != i && doc.Outline(k).Length >= 3).ToArray();
                var labels = profiles.Select(k => Kind(doc.Items[k].Type) + " " + (k + 1)).ToArray();
                var last = Combo(L("Крайно сечение", "End section"), labels, labels.Length == 0 ? -1 : 0);
                var middle = Combo(L("Междинно сечение", "Middle section"), [L("Без", "None"), .. labels]);
                var height = Field(L("Разстояние", "Distance"), 35);
                Label(properties, L("Начертайте контурите в една скица. Крайният се повдига по нормалата, а междинният е на половината височина.", "Draw profiles in one sketch. The end is lifted along the normal. The optional middle section is halfway up."));
                apply = () =>
                {
                    double h = Num(height);
                    if (last.SelectedIndex < 0 || middle.SelectedIndex == last.SelectedIndex + 1 || Math.Abs(h) < .01) throw new InvalidDataException("profile");
                    List<object> sections = [];
                    if (middle.SelectedIndex > 0) sections.Add(Section(doc, profiles[middle.SelectedIndex - 1], h / 2));
                    sections.Add(Section(doc, profiles[last.SelectedIndex], h));
                    var ids = new List<int> { i };
                    if (middle.SelectedIndex > 0) ids.Add(profiles[middle.SelectedIndex - 1]);
                    ids.Add(profiles[last.SelectedIndex]);
                    Record(op, [height.Text], ids.ToArray(), [], [], doc with { Profile = i });
                };
            }
            else
            {
                Label(properties, L("Траектория   ·   U  V  W", "Path   ·   U  V  W"), true);
                var input = new TextBox
                {
                    AcceptsReturn = true,
                    Text = "0 0 30\r\n25 0 55",
                    MinHeight = 82,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = new Thickness(10, 4, 10, 5),
                    Padding = new Thickness(6),
                    FontFamily = new FontFamily("Consolas")
                };
                properties.Children.Add(input);
                Label(properties, L("Въведете точки спрямо центъра на профила. Началото 0 0 0 се добавя автоматично. Първата отсечка е по нормалата W.", "Points relative to the profile center. Start 0 0 0 is automatic. First segment along the normal W."));
                apply = () =>
                {
                    var loop = doc.Outline(i); if (loop.Length < 3) throw new InvalidDataException("profile");
                    var r = Rect.Empty; foreach (var p in loop) r.Union(p);
                    var c = r.TopLeft + (r.BottomRight - r.TopLeft) / 2;
                    var path = new List<double[]> { XYZ(doc.World(c, 0)) };
                    foreach (var line in input.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var values = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                        if (values.Length != 3 || path.Count > 50) throw new InvalidDataException("path");
                        double[] a = new double[3];
                        var env = new Parameters(design.Variables);
                        for (int k = 0; k < 3; k++) { a[k] = env.Value(values[k]); if (Math.Abs(a[k]) > 20000) throw new InvalidDataException("path"); }
                        if (path.Count == 1 && (a[0] != 0 || a[1] != 0 || a[2] == 0)) throw new InvalidDataException("path");
                        path.Add(XYZ(doc.World(c + new Vector(a[0], a[1]), a[2])));
                    }
                    if (path.Count < 2) throw new InvalidDataException("path");
                    Record(op, input.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries), [i], [], [], doc with { Profile = i });
                };
            }
            return true;
        }
        if (op is not ("Shell" or "Thread" or "Mirror" or "Rectangular" or "Circular")) return false;
        string[] data = [bodies[target].Data];
        if (op is "Shell" or "Thread")
        {
            Label(properties, FaceTitle(), true);
            if (op == "Thread")
            {
                var cyl = bodies[target].Faces.Select((f, id) => (f, id)).Where(x => x.f.Kind == "cylinder").ToArray();
                if (cyl.Length > 0)
                {
                    var chooser = Combo(L("Цилиндрична стена", "Cylinder face"), cyl.Select(x => $"{x.id + 1}   ·   Ø {x.f.Radius * 2:0.###}   " + (x.f.Internal ? L("вътр.", "in") : L("външ.", "out"))).ToArray(), Array.FindIndex(cyl, x => x.id == picked));
                    chooser.SelectionChanged += (_, _) => { if (chooser.SelectedIndex >= 0) { picked = cyl[chooser.SelectedIndex].id; edges.Clear(); ShowScene(false); } };
                }
            }
            if (op == "Shell")
            {
                var d = Field(L("Дебелина", "Thickness"), 2);
                Label(properties, L("Щракнете върху стената за премахване. Дебелината се отлага навътре.", "Click the face to remove. The wall is offset inward."));
                apply = () =>
                {
                    if (Picked == null) throw new InvalidDataException("face");
                    Record(op, [d.Text], [picked], [target], [target]);
                };
            }
            else
            {
                var selector = Combo(L("Метрична стъпка", "Metric pitch"), [L("По размер", "Custom"), .. metric.Select(m => $"M{m.size} × {m.pitch}")]);
                var pitch = Field(L("Стъпка", "Pitch"), 1);
                selector.SelectionChanged += (_, _) =>
                {
                    if (selector.SelectedIndex > 0) pitch.Text = metric[selector.SelectedIndex - 1].pitch.ToString();
                    pitch.IsEnabled = selector.SelectedIndex == 0;
                };
                if (Picked?.Kind == "cylinder")
                {
                    int index = Array.FindIndex(metric, m => Math.Abs((Picked.Internal ? m.pilot : m.size) - 2 * Picked.Radius) < .005);
                    selector.SelectedIndex = index + 1;
                }
                var direction = Combo(L("Посока", "Hand"), [L("Дясна", "Right"), L("Лява", "Left")]);
                Label(properties, L("Изберете цяла цилиндрична стена. Геометрична резба по цялата дължина с приближен профил 60°. Без допуски.", "Select a full cylinder. Full-length modeled thread with approximate 60° profile. No tolerances."));
                apply = () =>
                {
                    if (Picked?.Kind != "cylinder") throw new InvalidDataException("cylinder");
                    if (selector.SelectedIndex > 0)
                    {
                        var m = metric[selector.SelectedIndex - 1];
                        if (Math.Abs(2 * Picked.Radius - (Picked.Internal ? m.pilot : m.size)) > .005) throw new InvalidDataException("diameter");
                    }
                    Record(op, [pitch.Text], [picked, direction.SelectedIndex], [target], [target]);
                };
            }
        }
        else if (op == "Mirror")
        {
            var plane = Combo(L("Равнина", "Mirror plane"), ["YZ   /   X", "XZ   /   Y", "XY   /   Z"]);
            var d = Field(L("Позиция", "Position"), 0);
            apply = () => { var axis = Unit(plane.SelectedIndex); Record(op, [d.Text], [plane.SelectedIndex], [target], []); };
        }
        else if (op == "Rectangular")
        {
            var plane = Combo(L("Равнина", "Plane"), ["XY", "XZ", "YZ"]);
            var nx = Field(L("Колони", "Columns"), 3); var dx = Field(L("Стъпка 1", "Spacing 1"), 50);
            var ny = Field(L("Редове", "Rows"), 2); var dy = Field(L("Стъпка 2", "Spacing 2"), 50);
            apply = () =>
            {
                string a = plane.SelectedItem.ToString(); int x = Count(nx), y = Count(ny);
                if (x * y < 2 || x * y + bodies.Length - 1 > 100 || (x > 1 && Num(dx) == 0) || (y > 1 && Num(dy) == 0)) throw new InvalidDataException("limit");
                Record(op, [nx.Text, dx.Text, ny.Text, dy.Text], [a[0] - 'X', a[1] - 'X'], [target], []);
            };
        }
        else
        {
            var axis = Combo(L("Ос", "Axis"), ["X", "Y", "Z"], 2);
            var x = Field("X", 0); var y = Field("Y", 0); var z = Field("Z", 0);
            var count = Field(L("Брой", "Count"), 6); var a = Field(L("Ъгъл °", "Angle °"), 360);
            apply = () =>
            {
                int n = Count(count); if (n < 2 || n + bodies.Length - 1 > 100) throw new InvalidDataException("limit");
                Record(op, [x.Text, y.Text, z.Text, count.Text, a.Text], [axis.SelectedIndex], [target], []);
            };
        }
        if (op is "Rectangular" or "Circular" or "Mirror") Label(properties, L("Копията са отделни тела. Броят включва оригинала.", "Copies are separate bodies. Counts include the original."));
        return true;
    }
}




