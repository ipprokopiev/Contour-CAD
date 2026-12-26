using System.Windows.Shapes;

partial class Studio
{
    // One retained set of controls per viewport. The same cube also serves
    // assembly, extrusion, fabrication, CAM and print windows.
    sealed class CubeState
    {
        public Button Home;
        public readonly Polygon[] Faces = new Polygon[3];
        public readonly TextBlock[] Labels = new TextBlock[3];
        public readonly bool[] Positive = new bool[3];
        public Vector3D Direction;
        public double Yaw, Pitch;
        public Action<double,double> Rotate;
        public void Drag(double yaw, double pitch, Vector delta)
        {
            const double rate = Math.Tau / 300;
            Rotate(yaw - delta.X * rate, pitch + delta.Y * rate);
        }
        public bool English, Dark;
        public Action<double, double> Orient;
    }
    readonly System.Windows.Shapes.Line[] axisLines = new System.Windows.Shapes.Line[3];
    readonly TextBlock[] axisLabels = new TextBlock[3];
    static readonly Vector3D[] basisAxes = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];
    void Triad(Vector3D right, Vector3D up)
    {
        for (int i = 0; i < 3; i++)
        {
            if (axisLines[i] == null)
            {
                axes.Children.Add(axisLines[i] = new System.Windows.Shapes.Line { X1 = 45, Y1 = 45, StrokeThickness = 2.5 });
                axes.Children.Add(axisLabels[i] = new TextBlock { Text = "XYZ"[i].ToString(), FontWeight = FontWeights.Bold, FontSize = 12 });
            }
            double x = Vector3D.DotProduct(basisAxes[i], right), y = -Vector3D.DotProduct(basisAxes[i], up);
            var brush = B(i == 0 ? (dark ? "#FF8066" : "#CB463D") : i == 1 ? (dark ? "#6CEAA0" : "#26954F") : (dark ? "#75B9FF" : "#1778D0"));
            var line = axisLines[i]; var text = axisLabels[i];
            line.X2 = 45 + x * 32; line.Y2 = 45 + y * 32; line.Stroke = text.Foreground = brush;
            Canvas.SetLeft(text, 41 + 40 * x); Canvas.SetTop(text, 37 + 40 * y);
        }
    }
    CubeState CreateCube(Canvas host)
    {
        var state = new CubeState();
        host.Tag = state;
        Point start = default;
        int selected = -1;
        double initialYaw = 0, initialPitch = 0;
        bool moved = false, positive = false;
        host.LostMouseCapture += (_,_) => { selected = -1; host.Cursor = null; };
        host.MouseMove += (_,e) =>
        {
            if (selected < 0 || !host.IsMouseCaptured) return;
            e.Handled = true;
            if (e.LeftButton != MouseButtonState.Pressed) { host.ReleaseMouseCapture(); return; }
            var delta = e.GetPosition(host) - start;
            if (!moved && delta.Length < 4) return;
            moved = true;
            host.Cursor = Cursors.SizeAll;
            state.Drag(initialYaw, initialPitch, delta);
        };
        host.MouseLeftButtonUp += (_,e) =>
        {
            if (selected < 0) return;
            e.Handled = true;
            int axis = selected;
            host.ReleaseMouseCapture();
            if (moved) return;
            if (axis == 2) state.Orient(-Math.PI / 2, positive ? 1.57079 : -1.57079);
            else state.Orient(axis == 0 ? (positive ? 0 : Math.PI) : (positive ? Math.PI / 2 : -Math.PI / 2), 0);
        };
        for (int i = 0; i < 3; i++)
        {
            int axis = i;
            var fill = B(i == 2 ? "#F9FCFF" : i == 1 ? "#CDDEEA" : "#A7BDD2");
            var poly = state.Faces[i] = new Polygon { Points = new PointCollection { new(), new(), new(), new() }, Fill = fill, Stroke = B("#5D788F"), StrokeThickness = 1, Cursor = Cursors.Hand };
            poly.MouseEnter += (_, _) => poly.Fill = B("#77CDF7");
            poly.MouseLeave += (_, _) => poly.Fill = fill;
            poly.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                start = e.GetPosition(host);
                initialYaw = state.Yaw; initialPitch = state.Pitch;
                positive = state.Positive[axis]; moved = false;
                if (host.CaptureMouse()) selected = axis;
            };
            host.Children.Add(poly);
            host.Children.Add(state.Labels[i] = new TextBlock { FontSize = 8, FontWeight = FontWeights.Bold, IsHitTestVisible = false, Width = 44, TextAlignment = TextAlignment.Center, Foreground = B("#263D55") });
        }
        var home = state.Home = Btn(host, "⌂   ISO", () => state.Orient(-.785, .615));
        home.Padding = new Thickness(6, 1, 6, 1); Canvas.SetLeft(home, 34); Canvas.SetTop(home, 110);
        return state;
    }
    static Vector3D CameraUp(Vector3D v, double yaw) => Vector3D.CrossProduct(v,new Vector3D(-Math.Sin(yaw),Math.Cos(yaw),0));
    internal void NavCube(Vector3D v, Canvas cube, double yaw, double pitch, OrthographicCamera camera, Action<double, double> View, Action<double,double> rotate)
    {
        var state = cube.Tag as CubeState ?? CreateCube(cube);
        state.Orient = View;
        state.Rotate = rotate;
        state.Pitch = pitch;
        camera.UpDirection = CameraUp(v,yaw);
        if (state.Direction == v && state.Yaw == yaw && state.English == en && state.Dark == dark) return;
        state.Direction = v; state.Yaw = yaw; state.English = en; state.Dark = dark;
        foreach (var face in state.Faces) face.ToolTip = L("Влачи за 360° · Щракни за изглед", "Drag to orbit 360° · Click for view");
        var home = state.Home; home.Background = Soft; home.Foreground = Ink;
        var right = new Vector3D(-Math.Sin(yaw), Math.Cos(yaw), 0);
        var up = Vector3D.CrossProduct(v, right);
        if (cube == this.cube) Triad(right, up);
        Point P(Vector3D a) => new(66 + Vector3D.DotProduct(a, right) * 32, 61 - Vector3D.DotProduct(a, up) * 32);
        for (int i = 0; i < 3; i++)
        {
            double d = Vector3D.DotProduct(v, basisAxes[i]);
            var face = state.Faces[i]; var label = state.Labels[i];
            face.Visibility = Math.Abs(d) < .005 ? Visibility.Collapsed : Visibility.Visible;
            label.Visibility = Math.Abs(d) < .4 ? Visibility.Collapsed : Visibility.Visible;
            if (Math.Abs(d) < .005) continue;
            bool pos = state.Positive[i] = d > 0;
            var n = basisAxes[i] * Math.Sign(d); var a = basisAxes[(i + 1) % 3]; var b = basisAxes[(i + 2) % 3];
            var pts = face.Points;
            pts[0] = P(n + a + b); pts[1] = P(n - a + b); pts[2] = P(n - a - b); pts[3] = P(n + a - b);
            if (Math.Abs(d) < .4) continue;
            label.Text = i == 2 ? (pos ? L("ГОРЕ", "TOP") : L("ДОЛУ", "BASE")) : i == 1 ? (pos ? L("ОТЗАД", "BACK") : L("ОТПРЕД", "FRONT")) : (pos ? L("ДЯСНО", "RIGHT") : L("ЛЯВО", "LEFT"));
            var c = P(n); Canvas.SetLeft(label, c.X - 22); Canvas.SetTop(label, c.Y - 5);
        }
    }
}
