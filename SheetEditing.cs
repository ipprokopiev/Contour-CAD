using System.Text.Json;
using System.Windows.Controls.Primitives;
partial class MetalWindow
{
    bool tray;
    Button flangeButton, hemButton, removeButton, undoSheet, redoSheet;
    readonly Stack<MetalSpec> back = [], forward = [];
    ComboBox kind;
    TextBox sizeY, countX, countY, stepX, stepY;
    static bool Horizontal(double[] a) => a.Length > 5 && a[5] == 1;
    double SheetWidth => last.Outline.Max(p => p[1]);
    void InitSheetHistory()
    {
        undoSheet = Tool(tools, "↶", () => Recall(back, forward));
        redoSheet = Tool(tools, "↷", () => Recall(forward, back));
        undoSheet.ToolTip = T("Отмени промяна", "Undo sheet change");
        redoSheet.ToolTip = T("Повтори промяна", "Redo sheet change");
        HistoryState();
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || running || Keyboard.FocusedElement is TextBox) return;
            if (e.Key == Key.Z) Recall(back, forward);
            else if (e.Key == Key.Y) Recall(forward, back);
            else return;
            e.Handled = true;
        };
    }
    void HistoryState() { undoSheet.IsEnabled = back.Count != 0; redoSheet.IsEnabled = forward.Count != 0; }
    void Remember(MetalSpec next)
    {
        if (frame || JsonSerializer.Serialize(Spec) == JsonSerializer.Serialize(next)) return;
        back.Push(Spec); forward.Clear(); HistoryState();
    }
    void Recall(Stack<MetalSpec> from, Stack<MetalSpec> to)
    {
        if (!from.TryPeek(out var old)) return;
        EndPlacement();
        Compute(Request(old), res =>
        {
            to.Push(Spec); from.Pop(); Spec = old; Inputs(old); ShowResult(res, flat); HistoryState();
        });
    }
    internal static MetalSpec FromSketch(Sketch sketch, MetalSpec source)
    {
        var outside = sketch.Items.Where(i => i.Type == ShapeType.Rectangle).MaxBy(i => i.Bounds.Width * i.Bounds.Height);
        if (outside == null || sketch.Items.Any(i => i.Type == ShapeType.Line))
            throw new InvalidDataException("Начертайте външен правоъгълник и вътрешни кръгове или правоъгълници. / Use a rectangular outline with circles or rectangles inside.");
        var box = outside.Bounds;
        double Pad(int id)
        {
            if (!source.IsTray || source.Flanges[id][0] == 0) return 0;
            var wall = source.Flanges[id]; double a = Math.Abs(wall[1]);
            var row = source.Table.FirstOrDefault(v => v[0] == a);
            return wall[0] + (row == null ? Math.PI * a / 180 * (source.R + source.T * source.K) : row[1]);
        }
        var holes = new List<double[]>(); var windows = new List<double[]>();
        foreach (var item in sketch.Items.Where(o => o != outside))
        {
            var b = item.Bounds;
            if (b.Left <= box.Left || b.Top <= box.Top || b.Right >= box.Right || b.Bottom >= box.Bottom)
                throw new InvalidDataException("Изрез извън дъното / Cutout outside base");
            double x = b.Left + b.Width / 2 - box.Left + Pad(0), y = b.Top + b.Height / 2 - box.Top + Pad(2);
            if (item.Type == ShapeType.Circle) holes.Add([x, y, b.Width]);
            else windows.Add([x, y, b.Width, b.Height]);
        }
        if (sketch.Items.Length != holes.Count + windows.Count + 1) throw new InvalidDataException("Дублиран контур / Duplicate outline");
        return source with { Width = box.Height, Runs = [box.Width], Angles = [], Holes = holes.ToArray(), Slots = [], Windows = windows.ToArray() };
    }
    void TrayFields(MetalSpec m)
    {
        Heading(T("БОРД 1–179° · Влачи в 3D", "RETURN 1–179° · Drag in 3D"));
        var rowLip = Row(options);
        lipDirection = Choice([T("Навътре","Inward"),T("Навън","Outward")],lipDirection?.SelectedIndex ?? 0,rowLip);
        var angleRow=Row(options);
        angleRow.Children.Add(new TextBlock { Text=T("Нов ъгъл при влачене","New drag angle"),VerticalAlignment=VerticalAlignment.Center });
        dragAngle=Field(dragAngle?.Text ?? "90",angleRow,60);
        angleRow.Children.Add(new TextBlock { Text="°",VerticalAlignment=VerticalAlignment.Center });
        Tool(rowLip,T("Покажи 3D","Show 3D"),()=>Run("view",false),true);
        Note(options,T("Оранжево за борд, зелено за следваща сгъвка. Влачи към предната сгъвка. Знакът + или − задава посоката, 0 премахва сгъвката.", "Orange for return, green for next fold. Drag toward the previous bend. Use + or − for direction, 0 to remove."));
        Heading(T("Дъно · дължина X, mm", "Base · length X, mm"));
        fields["base"] = Input(Exact(m.Runs[0]), options);
        Heading(T("Стена       Права      Ъгъл °", "Wall          Run          Angle °"));
        var labels = new[] { T("Лява", "Left"), T("Дясна", "Right"), T("Предна", "Front"), T("Задна", "Rear") };
        for (int i = 0; i < 4; i++)
        {
            int id = i;
            var row = Row(options);
            var b = Tool(row, labels[i], () => fields["a" + id].Text = Exact(-Parse(fields["a" + id])));
            b.Width = 71; b.Padding = new Thickness(1, 5, 1, 5); b.ToolTip = T("Обърни посоката", "Reverse bend");
            fields["f" + i] = Input(Exact(m.Flanges[i][0]), row, 55);
            fields["a" + i] = Input(Exact(m.Flanges[i][1]), row, 44);
            for (int j=0;j<=m.ExtraLips[i].Length;j++)
            {
                var line=Row(options);
                line.Children.Add(new TextBlock { Text=T("Борд ","Lip ")+(j+1), Width=67, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(4,0,0,0) });
                fields[j==0 ? "lip"+i : $"extra{i}_{j}"]=Input(Exact(j==0 ? m.Lips[i] : m.ExtraLips[i][j-1]),line,55);
                line.Children.Add(new TextBlock { Text=" mm ", VerticalAlignment=VerticalAlignment.Center });
                fields[$"angle{i}_{j}"]=Input(Exact(m.LipAngles[i][j]),line,52);
                line.Children.Add(new TextBlock { Text="°", VerticalAlignment=VerticalAlignment.Center });
            }
        }
        Note(options, T("Дължина 0 премахва стената. Натиснете името за обратна посока. В разгъвката влачете сините дръжки.", "Set length to 0 to omit a wall. Click the side name to reverse it. Drag blue handles in flat view."));
    }
    void ShapeFields()
    {
        Heading(T("ИЗРЕЗ   /   Ø или X × Y, mm", "CUTOUT   /   Ø or X × Y, mm"));
        var row = Row(options);
        kind = Choice([T("Отвор", "Hole"), T("Прорез", "Slot"), T("Прозорец", "Window")], 0, row); kind.Width = 103;
        diameter = Field("8", row, 63); sizeY = Field("6", row, 63); sizeY.IsEnabled = false;
        kind.SelectionChanged += (_, _) =>
        {
            EndPlacement();
            sizeY.IsEnabled = kind.SelectedIndex != 0;
            diameter.Text = new[] { "8", "24", "25" }[kind.SelectedIndex]; sizeY.Text = kind.SelectedIndex == 2 ? "15" : "6";
        };
        Heading(T("Брой X, Y      /      Стъпка X, Y, mm", "Count X, Y      /      Pitch X, Y, mm"));
        row = Row(options);
        countX = Field("1", row, 48); countY = Field("1", row, 48);
        stepX = Field("32", row, 66); stepY = Field("20", row, 66);
        Tool(options, T("＋ Постави в разгъвката", "＋ Place on flat pattern"), () => StartShape(kind.SelectedIndex), true);
    }
    static double Parse(TextBox field)
    {
        if (!double.TryParse(field.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) || !double.IsFinite(n) || Math.Abs(n) > 100000)
            throw new InvalidDataException("Проверете размерите / Check dimensions");
        return n;
    }
    void StartShape(int id)
    {
        kind.SelectedIndex = id;
        kind.BringIntoView();
        Run("holes", true);
    }
    void BeginPlacement()
    {
        PaletteState(new[]{1,3,4}[kind.SelectedIndex]);
        placing = true; host.Cursor = Cursors.Cross;
        status.Text = kind.SelectedItem + "   ·   " + T("Ляв клик за поставяне   /   Десен за изтриване   /   Esc за край", "Click to place   /   Right click to remove   /   Esc to finish");
    }
    readonly System.Windows.Shapes.Path guide = new() { Stroke = Paint("#006AA3"), Fill = Paint("#425FBBEF"), StrokeThickness = 1.6, IsHitTestVisible = false };
    void EndPlacement() { if(!frame)PaletteState(0); ClearDistances(); StopBend(); placing = false; host.Cursor = null; guide.Data = null; }
    MetalSpec Placement(Point pt)
    {
        int id = kind.SelectedIndex;
        return Pattern(Spec, id, pt, Parse(diameter), id == 0 ? 0 : Parse(sizeY), Parse(countX), Parse(countY), Parse(stepX), Parse(stepY));
    }
    internal void PreviewShape(Point pos)
    {
        var pt = PatternPoint(pos, patternLeft, patternBottom, patternScale);
        try
        {
            int id = kind.SelectedIndex;
            var rows = Group(Placement(pt), id).Skip(Group(Spec, id).Length);
            var markers = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var row in rows)
            {
                double w = row[2] * patternScale, h = row[^1] * patternScale;
                if (w <= 0 || h <= 0) throw new InvalidDataException(T("Проверете размера.", "Check size."));
                double r = id == 2 ? 0 : Math.Min(w, h) / 2;
                markers.Children.Add(new RectangleGeometry(new Rect(patternLeft + row[0] * patternScale - w / 2, patternBottom - row[1] * patternScale - h / 2, w, h), r, r));
            }
            guide.Data = markers;
            MeasureCut(pt);
            status.Text = $"X {Num(pt.X)}    Y {Num(pt.Y)} mm     ·     {markers.Children.Count} × {kind.SelectedItem}     ·     " + T("Клик за поставяне   /   Esc за край", "Click to place   /   Esc to finish");
        }
        catch (InvalidDataException ex) { ClearDistances(); guide.Data = null; status.Text = ex.Message; }
    }
    static double[][] Group(MetalSpec spec, int id) => id switch { 0 => spec.Holes, 1 => spec.Slots, _ => spec.Windows };
    static MetalSpec ReplaceGroup(MetalSpec spec, int id, double[][] rows) => id switch { 0 => spec with { Holes = rows }, 1 => spec with { Slots = rows }, _ => spec with { Windows = rows } };
    internal static MetalSpec Pattern(MetalSpec spec, int id, Point point, double w, double h, double nx, double ny, double dx, double dy)
    {
        if (nx < 1 || ny < 1 || nx != Math.Floor(nx) || ny != Math.Floor(ny) || nx * ny + spec.Holes.Length + spec.Slots.Length + spec.Windows.Length > 100 ||
            (nx > 1 && dx == 0) || (ny > 1 && dy == 0)) throw new InvalidDataException("Брой, стъпка или лимит от 100 изреза / Count, pitch or 100 cutout limit");
        var rows = Group(spec, id).ToList();
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
            {
                double x = point.X + i * dx, y = point.Y + j * dy;
                rows.Add(id == 0 ? [x, y, w] : [x, y, w, h]);
            }
        return ReplaceGroup(spec, id, rows.ToArray());
    }
    void PlaceHole(Point pos, bool remove)
    {
        try
        {
            var pt = PatternPoint(pos, patternLeft, patternBottom, patternScale);
            int id = kind.SelectedIndex;
            MetalSpec candidate;
            if (remove)
            {
                var match = Enumerable.Range(0, 3).SelectMany(i => Group(Spec, i).Select(row => (i, row)))
                    .Where(x => Math.Abs(x.row[0] - pt.X) <= x.row[2] / 2 + 3 / patternScale && Math.Abs(x.row[1] - pt.Y) <= x.row[^1] / 2 + 3 / patternScale)
                    .OrderBy(x => (new Point(x.row[0], x.row[1]) - pt).Length).FirstOrDefault();
                if (match.row == null) return;
                id = match.i;
                candidate = RemoveCut(Spec,id,Array.IndexOf(Group(Spec,id),match.row));
            }
            else candidate = Placement(pt);
            var placed = remove ? null : Group(candidate,id)[Group(Spec,id).Length];
            Compute(Request(candidate), res =>
            {
                Remember(candidate); Spec = candidate;
                fields[new[] { "holes", "slots", "windows" }[id]].Text = RowsText(Group(candidate, id));
                var transform = sheetTransform.Matrix; ShowResult(res, true); sheetTransform.Matrix = transform; BeginPlacement();
                if(placed!=null) MeasureCut(pt,placed);
            });
        }
        catch (Exception e) { Error(e); }
    }
    string RowsText(double[][] rows) => string.Join("\n", rows.Select(row => string.Join("   ", row.Select(Exact))));
    internal static MetalSpec ResizeWall(MetalSpec s, int id, double length)
    {
        double delta = length - s.Flanges[id][0];
        double[][] Shift(double[][] source) => source.Select(row => new[] { row[0] + (id == 0 ? delta : 0), row[1] + (id == 2 ? delta : 0) }.Concat(row.Skip(2)).ToArray()).ToArray();
        return s with
        {
            Flanges = s.Flanges.Select((f, i) => i == id ? new[] { length, f[1] } : f).ToArray(),
            Holes = Shift(s.Holes),
            Slots = Shift(s.Slots),
            Polygons = Shift(s.Polygons),
            Marks = s.Marks.Select(a=>new[]{a[0]+(id==0?delta:0),a[1]+(id==2?delta:0),a[2]+(id==0?delta:0),a[3]+(id==2?delta:0)}).ToArray(),
            Windows = Shift(s.Windows)
        };
    }
    void Grips()
    {
        if (!Spec.IsTray) return;
        for (int side = 0; side < 4; side++)
        {
            int id = side; double length = Spec.Flanges[id][0]; if (length == 0) continue;
            double X = last.Length, Y = SheetWidth;
            // Each outer edge of the developed cross has two endpoints.
            var edge = last.Outline.Where(p => Math.Abs(p[id / 2] - (id % 2 == 0 ? 0 : id < 2 ? X : Y)) < 1e-6).ToArray();
            if (edge.Length != 2) continue;
            var grip = new Thumb
            {
                Width = id < 2 ? 12 : 32,
                Height = id < 2 ? 32 : 12,
                Cursor = id < 2 ? Cursors.SizeWE : Cursors.SizeNS,
                ToolTip = T("Влачете за дължина", "Drag for flange length") + "  ·  " + Num(length) + " mm"
            };
            var style = new FrameworkElementFactory(typeof(Border));
            style.SetValue(Border.BackgroundProperty, Paint("#007CC4")); style.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            style.SetValue(Border.BorderBrushProperty, Brushes.White); style.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            grip.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = style };
            var x = patternLeft + patternScale * edge.Average(p => p[0]) - grip.Width / 2;
            var y = patternBottom - patternScale * edge.Average(p => p[1]) - grip.Height / 2;
            Canvas.SetLeft(grip, x); Canvas.SetTop(grip, y); blank.Children.Add(grip);
            Point origin = new(); double value = length;
            grip.DragStarted += (_, _) => { EndPlacement(); origin = Mouse.GetPosition(blank); };
            grip.DragDelta += (_, _) =>
            {
                var d = Mouse.GetPosition(blank) - origin; double sign = id == 0 || id == 3 ? -1 : 1;
                value = Math.Clamp(Math.Round(length + sign * (id < 2 ? d.X : d.Y) / patternScale, 1), .1, 10000);
                double diff = (value - length) * patternScale * sign;
                if (id < 2) Canvas.SetLeft(grip, x + diff); else Canvas.SetTop(grip, y + diff);
                status.Text = T("Права част", "Straight length") + "   " + Num(value) + " mm";
            };
            grip.DragCompleted += (_, e) =>
            {
                Canvas.SetLeft(grip, x); Canvas.SetTop(grip, y);
                if (e.Canceled || value == length) return;
                try
                {
                    if (JsonSerializer.Serialize(ReadSpec()) != JsonSerializer.Serialize(Spec))
                        throw new InvalidDataException(T("Първо обновете модела.", "Update the model first."));
                    var next = ResizeWall(Spec, id, value);
                    Compute(Request(next), res =>
                    {
                        Remember(next); Spec = next; Inputs(next); ShowResult(res, true);
                    });
                }
                catch (Exception ex) { Error(ex); }
            };
        }
    }
}
