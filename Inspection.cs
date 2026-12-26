using System.Windows.Shapes;
partial class Studio
{
    internal bool measure = true;
    readonly Canvas annotations = new() { IsHitTestVisible = false, ClipToBounds = true };
    void Dimensions3D(Vector3D right, Vector3D up, Vector3D view)
    {
        annotations.Children.Clear();
        double width = stage.ActualWidth, height = stage.ActualHeight;
        if (!measure || width < 120 || height < 100 || active < 0) return;
        var center = camera.Position - view * span * 4;
        double scale = width / camera.Width;
        var bb = bodies[active].Bounds;
        var points = new Point[8];
        for (int i = 0; i < 8; i++)
        {
            Vector3D delta = new Point3D(bb[(i & 1) == 0 ? 0 : 3], bb[(i & 2) == 0 ? 1 : 4], bb[(i & 4) == 0 ? 2 : 5]) - center;
            points[i] = new Point(width / 2 + scale * Vector3D.DotProduct(delta, right), height / 2 - scale * Vector3D.DotProduct(delta, up));
        }
        var pen = B(dark ? "#ACD8EF" : "#346785");
        void Line(Point p, Point q, double weight = 1) => annotations.Children.Add(new System.Windows.Shapes.Line
        {
            X1 = p.X,
            Y1 = p.Y,
            X2 = q.X,
            Y2 = q.Y,
            Stroke = pen,
            StrokeThickness = weight
        });
        void Arrow(Point p, Vector v, Vector normal)
        {
            annotations.Children.Add(new Polygon { Points = new PointCollection { p, p + v * 8 + normal * 2.7, p + v * 8 - normal * 2.7 }, Fill = pen });
        }
        for (int axis = 0; axis < 3; axis++)
        {
            int mask = 1 << axis; var diff = points[mask] - points[0];
            if (diff.Length < 29) continue;
            var tangent = diff; tangent.Normalize();
            var normal = new Vector(-tangent.Y, tangent.X);
            if (axis == 2 ? normal.X < 0 : normal.Y < 0) normal = -normal;
            int k = Enumerable.Range(0, 8).Where(i => (i & mask) == 0).MaxBy(i => Vector.Multiply(points[i] - points[0], normal));
            Point a = points[k], b = points[k + mask];
            Point p = a + normal * 29, q = b + normal * 29;
            Line(a + normal * 3, p + normal * 6); Line(b + normal * 3, q + normal * 6);
            Line(p, q); Arrow(p, tangent, normal); Arrow(q, -tangent, normal);
            var mid = p + diff * .5;
            if (axis == 2) mid += normal * 27;
            var label = new Border
            {
                Background = Paper,
                BorderBrush = LineColor(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Child =
                new TextBlock { Text = $"{"XYZ"[axis]}  {bb[axis + 3] - bb[axis]:0.###}", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = pen, Padding = new Thickness(6, 2, 6, 2) }
            };
            label.Measure(new Size(300, 40)); double w = label.DesiredSize.Width;
            Canvas.SetLeft(label, Math.Clamp(mid.X - w / 2, 2, Math.Max(2, width - w - 2)));
            Canvas.SetTop(label, Math.Clamp(mid.Y - label.DesiredSize.Height / 2, 2, height - 26)); annotations.Children.Add(label);
        }
        Brush LineColor() => B(dark ? "#546A7E" : "#B4CCDA");
    }
}
