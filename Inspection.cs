using System.Windows.Shapes;
partial class Studio
{
    internal bool measure = true;
    readonly Canvas annotations = new() { IsHitTestVisible = false, ClipToBounds = true };
    readonly System.Windows.Shapes.Path dimensionLines = new(), dimensionArrows = new();
    readonly Border[] dimensionLabels = new Border[3];
    readonly Point[] corners = new Point[8];
    void Dimensions3D(Vector3D right, Vector3D up, Vector3D view)
    {

        double width = stage.ActualWidth, height = stage.ActualHeight;
        if (!measure || width < 120 || height < 100 || active < 0) { annotations.Visibility = Visibility.Collapsed; return; }
        annotations.Visibility = Visibility.Visible;
        if (annotations.Children.Count == 0)
        {
            annotations.Children.Add(dimensionLines);
            annotations.Children.Add(dimensionArrows);
            for (int axis = 0; axis < 3; axis++)
            {
                var text = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Padding = new Thickness(6, 2, 6, 2) };
                dimensionLabels[axis] = new Border { Child = text, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3) };
                annotations.Children.Add(dimensionLabels[axis]);
            }
        }
        var center = camera.Position - view * span * 4;
        double scale = width / camera.Width;
        var bb = bodies[active].Bounds;
        var points = corners;
        for (int i = 0; i < 8; i++)
        {
            Vector3D delta = new Point3D(bb[(i & 1) == 0 ? 0 : 3], bb[(i & 2) == 0 ? 1 : 4], bb[(i & 4) == 0 ? 2 : 5]) - center;
            points[i] = new Point(width / 2 + scale * Vector3D.DotProduct(delta, right), height / 2 - scale * Vector3D.DotProduct(delta, up));
        }
        var pen = B(dark ? "#ACD8EF" : "#346785");
        var lines = new StreamGeometry(); var arrows = new StreamGeometry();
        using (var strokes = lines.Open())
        using (var tips = arrows.Open())
        {
            void Line(Point p, Point q)
            {
                strokes.BeginFigure(p, false, false); strokes.LineTo(q, true, false);
            }
            void Arrow(Point p, Vector v, Vector normal)
            {
                tips.BeginFigure(p, true, true);
                tips.LineTo(p + v * 8 + normal * 2.7, false, false);
                tips.LineTo(p + v * 8 - normal * 2.7, false, false);
            }
            for (int axis = 0; axis < 3; axis++)
            {
                int mask = 1 << axis; var diff = points[mask] - points[0];
                var label = dimensionLabels[axis];
                label.Visibility = diff.Length < 29 ? Visibility.Collapsed : Visibility.Visible;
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
                label.Background = Paper; label.BorderBrush = LineColor();
                var text = (TextBlock)label.Child; text.Foreground = pen;
                text.Text = $"{"XYZ"[axis]}  {bb[axis + 3] - bb[axis]:0.###}";
                label.Measure(new Size(300, 40)); double w = label.DesiredSize.Width;
                Canvas.SetLeft(label, Math.Clamp(mid.X - w / 2, 2, Math.Max(2, width - w - 2)));
                Canvas.SetTop(label, Math.Clamp(mid.Y - label.DesiredSize.Height / 2, 2, height - 26));
            }
        }
        lines.Freeze(); arrows.Freeze();
        dimensionLines.Data = lines; dimensionLines.Stroke = pen;
        dimensionArrows.Data = arrows; dimensionArrows.Fill = pen;
        Brush LineColor() => B(dark ? "#546A7E" : "#B4CCDA");
    }
}
