partial class Board : FrameworkElement
{
    readonly Studio ui;
    Sketch Doc => ui.doc;
    public ShapeType? Tool;
    public bool Snap = true, Dimensions = true;
    public double Scale = 4;
    Point center, mouse, last;
    Point? start, drag;
    int handle;
    bool pan, magnet;
    Entity preview;
    readonly List<(Rect box, int index, bool second)> labels = new();
    double W => ActualWidth;
    double H => ActualHeight;
    double Step => Math.Pow(10, Math.Floor(Math.Log10(45 / Scale))) switch
    {
        var v when v * Scale < 9 => v * 5,
        var v when v * Scale < 20 => v * 2,
        var v => v
    };
    public Point Screen(Point p) => new(W / 2 + (p.X - center.X) * Scale, H / 2 - (p.Y - center.Y) * Scale);
    Point World(Point p) => new(center.X + (p.X - W / 2) / Scale, center.Y - (p.Y - H / 2) / Scale);
    public void Fit()
    {
        var r = Rect.Empty;
        foreach (var e in Doc.Items) r.Union(e.Bounds);
        if (Doc.Base != null) foreach (var p in Doc.Base.Border) r.Union(p);
        center = r.IsEmpty ? new() : r.TopLeft + (r.BottomRight - r.TopLeft) / 2;
        Scale = r.IsEmpty ? 4 : Math.Clamp(Math.Min(Math.Max(100, W - 140) / Math.Max(.1, r.Width),
                      Math.Max(100, H - 140) / Math.Max(.1, r.Height)), .003, 5000);
        InvalidateVisual();
    }
    public void Reset(ShapeType? tool = null)
    {
        ClearInput(); DimensionMode=false;
        start = null; preview = null; drag = null; pan = false; magnet = false; Tool = tool;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = tool == null ? Cursors.Arrow : Cursors.Cross;
        InvalidateVisual();
    }
    public Board(Studio studio)
    {
        ui = studio; ClipToBounds = true; Focusable = true;
        MouseWheel += (_, e) =>
        {
            var p = e.GetPosition(this); var before = World(p);
            Scale = Math.Clamp(Scale * Math.Pow(1.16, e.Delta / 120d), .003, 5000);
            center += before - World(p); Move(p);
        };
        MouseDown += (_, e) =>
        {
            Focus(); var p = e.GetPosition(this);
            if (e.ChangedButton == MouseButton.Right) { if (Tool != null || DimensionMode) ui.SetTool(null); else ui.SketchMenu(); return; }
            if (e.ChangedButton == MouseButton.Middle) { if(ui.Only2D && e.ClickCount==2){Fit();return;} pan = true; last = p; CaptureMouse(); return; }
            if (e.ChangedButton == MouseButton.Left && !pan) Down(p);
        };
        MouseMove += (_, e) => Move(e.GetPosition(this));
        MouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle) { pan = false; ReleaseMouseCapture(); }
            if (e.ChangedButton == MouseButton.Left && drag != null) Up(e.GetPosition(this));
        };
        LostMouseCapture += (_, _) => { pan = false; if (drag != null) { drag = null; preview = null; InvalidateVisual(); } };
        MouseLeave += (_, _) => { magnet = false; InvalidateVisual(); };
    }
    Point Locate(Point pt)
    {
        var raw = World(pt); magnet = false;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) || (ui.Only2D && (!Snap || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))) return raw;
        var best = 10 / Scale;
        var result = raw;
        void Consider(Point q)
        {
            var d = (raw - q).Length;
            if (d < best) { best = d; result = q; magnet = true; }
        }
        Consider(new());
        for (int i = 0; i < Doc.Items.Length; i++)
        {
            if (drag != null && i == ui.selected) continue;
            var e = Doc.Items[i]; Consider(e.A); Consider(e.B);
            if(ui.Only2D)
            {
                var mid=e.A+e.Delta*.5;
                if(e.Type==ShapeType.Line) Consider(mid);
                else
                {
                    if(e.Type==ShapeType.Circle)mid=e.A;
                    var bounds=e.Bounds;
                    Consider(new Point(mid.X,bounds.Top));Consider(new Point(mid.X,bounds.Bottom));
                    Consider(new Point(bounds.Left,mid.Y));Consider(new Point(bounds.Right,mid.Y));
                }
            }
            if (e.Type == ShapeType.Rectangle) { Consider(new(e.A.X, e.B.Y)); Consider(new(e.B.X, e.A.Y)); }
        }
        if (!magnet && Snap)
        {
            double s = Step / 5;
            result = new(Math.Round(raw.X / s) * s, Math.Round(raw.Y / s) * s);
        }
        return result;
    }
    (int, int) Hit(Point pt)
    {
        var p = World(pt);
        foreach (int i in Enumerable.Range(0, Doc.Items.Length).Reverse().OrderBy(i => i == ui.selected ? 0 : 1))
        {
            var e = Doc.Items[i];
            if ((e.A - p).Length * Scale < 8) return (i, 1);
            if ((e.B - p).Length * Scale < 8) return (i, 2);
            var b = e.Bounds;
            double distance = e.Type switch
            {
                ShapeType.Circle => Math.Abs((p - e.A).Length - e.Radius),
                ShapeType.Line => (p - (e.A + e.Delta * Math.Clamp(Vector.Multiply(p - e.A, e.Delta) / e.Delta.LengthSquared, 0, 1))).Length,
                _ => Math.Max(Math.Abs(p.X - b.Left - b.Width / 2) - b.Width / 2, Math.Abs(p.Y - b.Top - b.Height / 2) - b.Height / 2)
            };
            if (Math.Abs(distance) * Scale < 6) return (i, 0);
        }
        for (int i = Doc.Items.Length - 1; i >= 0; i--)
        {
            var e = Doc.Items[i];
            if (e.Type == ShapeType.Circle && (p - e.A).Length < e.Radius ||
               e.Type == ShapeType.Rectangle && e.Bounds.Contains(p)) return (i, 0);
        }
        return (-1, 0);
    }
    Entity Candidate(Point a, Point b)
    {
        var e = new Entity(Tool.Value, a, b);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            if (Tool == ShapeType.Rectangle) e = e with { Constraint = Rule.Square };
            if (Tool == ShapeType.Line) e = e with { Constraint = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? Rule.Horizontal : Rule.Vertical };
        }
        return ui.Only2D ? Sized(e.Adjust(b)) : e.Adjust(b);
    }
    public void Down(Point p)
    {
        mouse = Locate(p);
        if (Tool != null)
        {
            if (start == null) { start = mouse; preview = null; InvalidateVisual(); return; }
            var e = Candidate(start.Value, mouse);
            if (!e.Valid() || Doc.Items.Length >= 1000) { ui.Warn(); return; }
            ClearInput();
            start = Tool == ShapeType.Line && !Doc.Items.Any(q => q.Type == ShapeType.Line && (q.A == e.B || q.B == e.B)) ? e.B : null;
            if (start == null) Reset();
            preview = null; ui.Commit(Doc.Add(e), Doc.Items.Length); return;
        }
        foreach (var label in labels)
            if (label.index < Doc.Items.Length && label.box.Contains(p))
            {
                ui.Dimension(label.index, label.second); return;
            }
        var hit = Hit(p); handle = hit.Item2;
        if(DimensionMode)
        {
            if(hit.Item1<0)return;
            var target=Doc.Items[hit.Item1]; var box=target.Bounds; var pt=World(p);
            bool vertical=target.Type==ShapeType.Rectangle && Math.Min(Math.Abs(pt.X-box.Left),Math.Abs(pt.X-box.Right))<Math.Min(Math.Abs(pt.Y-box.Top),Math.Abs(pt.Y-box.Bottom));
            ui.Dimension(hit.Item1,vertical);return;
        }
        ui.SelectItem(hit.Item1);
        if (ui.selected >= 0)
        {
            drag = World(p); last = p; CaptureMouse();
        }
    }
    public void Move(Point p)
    {
        if (pan) { center += World(last) - World(p); last = p; }
        mouse = Locate(p);
        if (start is Point a) preview = Candidate(a, mouse);
        if (drag is Point anchor)
        {
            var e = Doc.Items[ui.selected];
            var delta = World(p) - anchor;
            if (Snap && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                double step = Step / 5;
                delta = new(Math.Round(delta.X / step) * step, Math.Round(delta.Y / step) * step);
            }
            preview = handle == 0 ? e with { A = e.A + delta, B = e.B + delta } : e.Adjust(mouse, handle == 1);
        }
        ui.Position(mouse, Step / 5);
        InvalidateVisual();
    }
    public void Up(Point p)
    {
        Move(p); var e = preview;
        bool moved = (p - last).Length >= 2;
        preview = null; drag = null; ReleaseMouseCapture(); InvalidateVisual();
        if (moved && e != Doc.Items[ui.selected]) ui.UpdateItem(e);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (W < 1 || H < 1) return;
        var ink = Studio.B(ui.dark ? "#8CCAFF" : "#195487"); var accent = Studio.B(ui.dark ? "#48E1CC" : "#008A83");
        var paper = Studio.B(ui.dark ? "#1B1E26" : "#FBFCFE");
        dc.DrawRectangle(paper, null, new Rect(0, 0, W, H));
        void Stroke(Point a, Point b, Brush color, double weight = 1) => dc.DrawLine(new Pen(color, weight), a, b);
        void Text(Point p, string s, Brush color, bool bg = false)
        {
            var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"), 12, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (bg) dc.DrawRoundedRectangle(paper, null, new Rect(p.X - 3, p.Y - 1, t.Width + 6, t.Height + 2), 3, 3);
            dc.DrawText(t, p);
        }
        var o = Screen(new());
        if (!ui.Only2D || ShowGrid) for (int level = 0; level < 2; level++)
        {
            var color = Studio.B(ui.dark ? (level == 0 ? "#232732" : "#323946") : level == 0 ? "#F0F3F8" : "#DCE4EF");
            double gap = Scale * Step / (level == 0 ? 5 : 1);
            if (gap < 4) continue;
            for (double x = o.X % gap; x < W; x += gap) Stroke(new(x, 0), new(x, H), color);
            for (double y = o.Y % gap; y < H; y += gap) Stroke(new(0, y), new(W, y), color);
        }
        if (Doc.Base != null)
        {
            var border = Doc.Base.Border;
            for (int i = 0; i < border.Length; i += 2) Stroke(Screen(border[i]), Screen(border[i + 1]), Studio.B(ui.dark ? "#A1B5CB" : "#687B92"), 2.1);
        }
        string axes = Doc.Axes;
        Brush Axis(char a) => Studio.B(a == 'X' ? "#D55A57" : a == 'Y' ? "#38905B" : "#427ADC");
        Stroke(new(0, o.Y), new(W, o.Y), Axis(axes[0]), 1.4);
        Stroke(new(o.X, 0), new(o.X, H), Axis(axes[1]), 1.4);
        Text(new(W - 20, Math.Clamp(o.Y - 22, 4, Math.Max(4, H - 24))), axes[0].ToString(), Axis(axes[0]), true);
        Text(new(Math.Clamp(o.X + 6, 4, Math.Max(4, W - 20)), 6), axes[1].ToString(), Axis(axes[1]), true);
        dc.DrawEllipse(Brushes.White, new Pen(Brushes.SlateGray, 1.5), o, 4, 4);
        if (ui.selected >= 0 && Doc.Items[ui.selected].Type == ShapeType.Line)
        {
            var loop = Doc.Outline(ui.selected);
            if (loop.Length >= 3)
            {
                var path = new StreamGeometry();
                using (var ctx = path.Open())
                {
                    ctx.BeginFigure(Screen(loop[0]), true, true);
                    ctx.PolyLineTo(loop.Skip(1).Select(Screen).ToArray(), true, false);
                }
                dc.DrawGeometry(Studio.B("#1800A18B"), null, path);
            }
        }
        labels.Clear();
        void Draw(Entity e, bool active, bool ghost, int index = -1)
        {
            var a = Screen(e.A); var b = Screen(e.B);
            var brush = ghost ? Studio.B("#D17814") : active ? accent : ink;
            var pen = new Pen(brush, active ? 2.5 : 1.8);
            var fill = Studio.B(active ? "#2000A18B" : "#112A79B0");
            if (e.Type == ShapeType.Line) dc.DrawLine(pen, a, b);
            if (e.Type == ShapeType.Rectangle) dc.DrawRectangle(fill, pen, new Rect(a, b));
            if (e.Type == ShapeType.Circle)
            {
                dc.DrawEllipse(fill, pen, a, e.Radius * Scale, e.Radius * Scale);
                if (active) Stroke(a, b, brush);
            }
            if (active || e.Type == ShapeType.Line)
                foreach (var q in new[] { a, b }) dc.DrawEllipse(Brushes.White, new Pen(brush, 1.6), q, active ? 4 : 2.5, active ? 4 : 2.5);
            if (Dimensions || ghost)
            {
                void Dimension(Point point, string value, bool second = false)
                {
                    if (e.Links != null) value = "ƒx  " + value;
                    Text(point, value, brush, true);
                    if (!ghost) labels.Add((new Rect(point.X - 2, point.Y - 1, Math.Max(12, value.Length * 7.2), 18), index, second));
                }
                var mid = a + (b - a) * .5;
                var tag = e.Constraint switch { Rule.Square => "  □", Rule.Horizontal => "  H", Rule.Vertical => "  V", _ => "" };
                if (e.Type == ShapeType.Rectangle)
                {
                    Dimension(new(mid.X - 12, Math.Min(a.Y, b.Y) - 22), $"{Math.Abs(e.Delta.X):0.###}" + tag);
                    Dimension(new(Math.Max(a.X, b.X) + 7, mid.Y - 9), $"{Math.Abs(e.Delta.Y):0.###}", true);
                }
                else if (e.Type == ShapeType.Circle)
                    Dimension(new(a.X - 16, a.Y - e.Radius * Scale - 22), $"Ø {2 * e.Radius:0.###}");
                else Dimension(new(mid.X + 6, mid.Y - 20), $"{e.Radius:0.###}" + tag);
            }
        }
        for (int i = 0; i < Doc.Items.Length; i++) Draw(Doc.Items[i], i == ui.selected, false, i);
        if (preview != null) Draw(preview, true, true);
        if(ui.Only2D && start!=null && preview!=null)
        {
            var pos=Screen(mouse);
            Text(new Point(Math.Clamp(pos.X+18,5,Math.Max(5,W-246)),Math.Clamp(pos.Y+20,6,Math.Max(6,H-26))),InputLabel(preview),accent,true);
        }
        if (start is Point s) dc.DrawEllipse(accent, null, Screen(s), 4, 4);
        if (Tool != null || drag != null)
        {
            var m = Screen(mouse);
            Stroke(new(m.X - 8, m.Y), new(m.X + 8, m.Y), ink); Stroke(new(m.X, m.Y - 8), new(m.X, m.Y + 8), ink);
            if (magnet) dc.DrawEllipse(null, new Pen(accent, 2), m, 7, 7);
        }
        Text(new(14, 12), axes + "    /    mm", ink, true);
    }
}
