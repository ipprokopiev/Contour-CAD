partial class Studio
{
    readonly System.Windows.Shapes.Path ground = new() { IsHitTestVisible = false, ClipToBounds = true, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, StrokeThickness = .75 };
    void DrawGround(Vector3D view)
    {
        double w = stage.ActualWidth, h = stage.ActualHeight;
        ground.Width = w; ground.Height = h;
        if (!grid || w < 1 || h < 1 || Math.Abs(view.Z) < .075) { ground.Data = null; return; }
        var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection); right.Normalize();
        var up = Vector3D.CrossProduct(right, camera.LookDirection); up.Normalize();
        var center = camera.Position - view * span * 4;
        double scale = w / camera.Width;
        var origin = center + view * ((bounds.Z - center.Z) / view.Z);
        double step = Math.Pow(10, Math.Floor(Math.Log10(58 / scale)));
        if (step * scale < 12) step *= 5; else if (step * scale < 25) step *= 2;
        double range = camera.Width * Math.Max(1, h / w) / Math.Abs(view.Z);
        int n = (int)Math.Min(160, Math.Ceiling(range / step) + 1);
        double x0 = Math.Round(origin.X / step) * step, y0 = Math.Round(origin.Y / step) * step;
        Point P(double x, double y)
        {
            var delta = new Point3D(x, y, bounds.Z) - center;
            return new(w / 2 + scale * Vector3D.DotProduct(delta, right), h / 2 - scale * Vector3D.DotProduct(delta, up));
        }
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            for (int i = -n; i <= n; i++)
            {
                double x = x0 + i * step, y = y0 + i * step;
                ctx.BeginFigure(P(x, y0 - range), false, false); ctx.LineTo(P(x, y0 + range), true, false);
                ctx.BeginFigure(P(x0 - range, y), false, false); ctx.LineTo(P(x0 + range, y), true, false);
            }
        }
        geom.Freeze(); ground.Data = geom; ground.Stroke = B(dark ? "#368DA7BD" : "#455B7890");
        ground.Opacity = .4 * Math.Min(1, Math.Abs(view.Z) * 3);
    }
}
