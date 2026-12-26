using System.Windows.Media.Media3D;
partial class CamWindow
{
    readonly Grid host = new() { ClipToBounds = true };
    readonly Viewport3D viewport = new();
    readonly OrthographicCamera cam = new() { NearPlaneDistance = .01, FarPlaneDistance = 1e8, UpDirection = new(0, 0, 1) };
    readonly Canvas cube = new() { Width = 134, Height = 136, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4) };
    readonly TextBlock legend = new() { Margin = new Thickness(14, 14, 0, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12, IsHitTestVisible = false };
    readonly TextBlock hint = new() { FontSize = 15, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    double yaw = -1.05, pitch = .81, eye = 1200;
    bool pathsVisible = true;
    Point3D focus;
    void InitCamScene()
    {
        root.Children.Add(host);
        host.Background = new LinearGradientBrush(app.dark ? Color.FromRgb(26, 41, 57) : Color.FromRgb(211, 225, 237), app.dark ? Color.FromRgb(52, 68, 85) : Color.FromRgb(249, 251, 253), 90);
        viewport.Camera = cam; host.Children.Add(viewport); host.Children.Add(cube); host.Children.Add(legend); host.Children.Add(hint); host.Children.Add(code);
        hint.Text = T("Изчислете траекторията", "Calculate toolpath");
        Point prev = default;
        host.MouseDown += (_, e) => { if (cube.IsMouseOver || code.IsVisible) return; host.CaptureMouse(); prev = e.GetPosition(host); };
        host.MouseUp += (_, _) => host.ReleaseMouseCapture();
        host.MouseMove += (_, e) =>
        {
            if (!host.IsMouseCaptured) return;
            var now = e.GetPosition(host); var d = now - prev; prev = now;
            if (e.MiddleButton == MouseButtonState.Pressed)
            {
                var right = Vector3D.CrossProduct(cam.LookDirection, cam.UpDirection); right.Normalize();
                var up = Vector3D.CrossProduct(right, cam.LookDirection); up.Normalize();
                focus += (-d.X * right + d.Y * up) * (cam.Width / Math.Max(1, host.ActualWidth));
            }
            else { yaw += d.X * .009; pitch = Math.Clamp(pitch + d.Y * .009, -1.57079, 1.57079); }
            Look();
        };
        host.MouseWheel += (_, e) => { if (!code.IsVisible) cam.Width = Math.Clamp(cam.Width * Math.Pow(1.13, -e.Delta / 120.0), .01, 1e7); };
        host.SizeChanged += (_, _) => FitCam();
    }
    void Stop() { timer.Stop(); play.Content = T("▶ Старт", "▶ Play"); }
    void Toggle()
    {
        if (timer.IsEnabled) { Stop(); return; }
        if (plan == null) return;
        code.Visibility = Visibility.Collapsed;
        if (playhead.Value >= playhead.Maximum) playhead.Value = 0;
        int n = (int)playhead.Value;
        elapsed = n == 0 ? 0 : plan.Path[n - 1].EndTime;
        if (n > 0) elapsed -= (1 - fraction) * (elapsed - (n > 1 ? plan.Path[n - 2].EndTime : 0));
        play.Content = T("Ⅱ Пауза", "Ⅱ Pause"); timer.Start();
    }
    double fraction = 1;
    void Jump(int n) { Stop(); code.Visibility = Visibility.Collapsed; fraction = 1; playhead.Value = n; RenderCam(); }
    void ShowIssue(Finding issue)
    {
        Stop(); code.Visibility = Visibility.Collapsed;
        filling = true; playhead.Value = issue.Segment + 1; filling = false;
        fraction = issue.Fraction; RenderCam();
    }
    void Tick()
    {
        if (plan == null) { Stop(); return; }
        elapsed += plan.Seconds / 220;
        int n = Math.Max(0, (int)playhead.Value - 1);
        while (n < plan.Path.Count && plan.Path[n].EndTime <= elapsed) n++;
        if (n == plan.Path.Count) { Jump(n); return; }
        double start = n == 0 ? 0 : plan.Path[n - 1].EndTime;
        fraction = Math.Clamp((elapsed - start) / (plan.Path[n].EndTime - start), 0, 1);
        filling = true; playhead.Value = n + 1; filling = false; RenderCam();
    }
    void View(double a, double b) { yaw = a; pitch = b; FitCam(); }
    void Look()
    {
        var v = new Vector3D(Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch));
        cam.Position = focus + eye * v; cam.LookDirection = -v;
        app.NavCube(v, cube, yaw, View);
    }
    void FitCam()
    {
        if (plan == null) return;
        var j = plan.Job;
        double size = Math.Sqrt(j.Width * j.Width + j.Height * j.Height), h = j.Stick + j.Safe + j.Holder * .58;
        eye = Math.Max(200, (size + h + j.Thickness) * 4);
        focus = new(j.Width / 2, j.Height / 2, (h - j.Thickness) * .19);
        cam.Width = 1.27 * Math.Max(size + j.Diameter, (size * .85 + (h + j.Thickness) * Math.Cos(pitch)) * host.ActualWidth / Math.Max(1, host.ActualHeight));
        Look();
    }
    void ClearCam()
    {
        viewport.Children.Clear(); legend.Text = ""; hint.Visibility = Visibility.Visible; progress.Text = "";
    }
    static void Quad(MeshGeometry3D m, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        int n = m.Positions.Count;
        m.Positions.Add(a); m.Positions.Add(b); m.Positions.Add(c); m.Positions.Add(d);
        foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(n + i);
    }
    static void Add(Model3DGroup g, MeshGeometry3D mesh, string color, bool glow = false)
    {
        if (mesh.Positions.Count == 0) return;
        mesh.Freeze();
        var material = new MaterialGroup();
        material.Children.Add(new DiffuseMaterial(Paint(color)));
        if (glow) material.Children.Add(new EmissiveMaterial(Paint(color)));
        else material.Children.Add(new SpecularMaterial(Paint("#344859"), 24));
        material.Freeze();
        g.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
    }
    static void Box(Model3DGroup group, double x, double y, double z, double X, double Y, double Z, string color)
    {
        var m = new MeshGeometry3D();
        Quad(m, new(x, y, Z), new(X, y, Z), new(X, Y, Z), new(x, Y, Z));
        Quad(m, new(x, y, z), new(x, Y, z), new(X, Y, z), new(X, y, z));
        Quad(m, new(x, y, z), new(X, y, z), new(X, y, Z), new(x, y, Z));
        Quad(m, new(X, y, z), new(X, Y, z), new(X, Y, Z), new(X, y, Z));
        Quad(m, new(X, Y, z), new(x, Y, z), new(x, Y, Z), new(X, Y, Z));
        Quad(m, new(x, Y, z), new(x, y, z), new(x, y, Z), new(x, Y, Z));
        Add(group, m, color);
    }
    static void Cylinder(Model3DGroup group, Point3D tip, double z, double height, double r, double upper, string color)
    {
        if (height < 1e-6) return;
        var m = new MeshGeometry3D();
        Point3D Pt(int i, double radius, double h) => new(tip.X + radius * Math.Cos(i * Math.PI / 24), tip.Y + radius * Math.Sin(i * Math.PI / 24), tip.Z + z + h);
        for (int i = 0; i < 48; i++)
        {
            Quad(m, Pt(i, r, 0), Pt(i + 1, r, 0), Pt(i + 1, upper, height), Pt(i, upper, height));
            Quad(m, Pt(i, upper, height), Pt(i + 1, upper, height), Pt(0, 0, height), Pt(0, 0, height));
            Quad(m, Pt(i + 1, r, 0), Pt(i, r, 0), Pt(0, 0, 0), Pt(0, 0, 0));
        }
        Add(group, m, color);
    }
    void Surface(Model3DGroup group, int n)
    {
        var s = plan.Stock; var j = plan.Job; var heights = s.AtMove(n, fraction, n == 0 ? null : plan.Path[n - 1]);
        var raw = new MeshGeometry3D(); var milled = new MeshGeometry3D(); var wall = new MeshGeometry3D(); var error = new MeshGeometry3D();
        for (int y = 0; y < s.NY; y++)
        {
            double a = y * s.DY, b = a + s.DY;
            int x = 0;
            while (x < s.NX)
            {
                int cell = y * s.NX + x; double z = heights[cell];
                bool Bad(int i) => s.Target != null && s.Target[i] - heights[i] > .03;
                bool bad = Bad(cell);
                int start = x;
                while (x < s.NX && heights[y * s.NX + x] == z && Bad(y * s.NX + x) == bad) x++;
                double l = start * s.DX, r = x * s.DX;
                if (z > -j.Thickness + 1e-6) Quad(bad ? error : z < 0 ? milled : raw, new(l, a, z), new(r, a, z), new(r, b, z), new(l, b, z));
                double left = start == 0 ? -j.Thickness : heights[cell - 1], right = x == s.NX ? -j.Thickness : heights[y * s.NX + x];
                if (left < z) Quad(wall, new(l, b, left), new(l, a, left), new(l, a, z), new(l, b, z));
                if (right < z) Quad(wall, new(r, a, right), new(r, b, right), new(r, b, z), new(r, a, z));
                for (int h = start; h < x; h++)
                {
                    double bottom = y == 0 ? -j.Thickness : heights[(y - 1) * s.NX + h], top = y == s.NY - 1 ? -j.Thickness : heights[(y + 1) * s.NX + h];
                    double p = h * s.DX, q = p + s.DX;
                    if (bottom < z) Quad(wall, new(p, a, bottom), new(q, a, bottom), new(q, a, z), new(p, a, z));
                    if (top < z) Quad(wall, new(q, b, top), new(p, b, top), new(p, b, z), new(q, b, z));
                }
            }
        }
        Add(group, raw, "#A7BECD"); Add(group, milled, "#4BB6A8"); Add(group, wall, "#527B98"); Add(group, error, "#F3543B");
    }
    Model3DGroup pathCache;
    MillPlan cached;
    Model3DGroup Lines()
    {
        if (cached == plan) return pathCache;
        var paths = new Model3DGroup(); var feed = new MeshGeometry3D(); var rapid = new MeshGeometry3D(); var plunges = new MeshGeometry3D();
        double width = Math.Max(plan.Job.Width, plan.Job.Height) * .00155;
        foreach (var m in plan.Path)
        {
            Vector3D lift = new(0, 0, width * .6);
            var a = m.A + lift; var b = m.B + lift; var delta = b - a;
            if (Math.Abs(delta.Z) > 0)
            {
                Vector3D v = new(width, 0, 0), u = new(0, width, 0);
                Quad(plunges, a - v, b - v, b + v, a + v); Quad(plunges, a - u, b - u, b + u, a + u);
            }
            else
            {
                var v = new Vector3D(-delta.Y, delta.X, 0); v.Normalize(); v *= width;
                Quad(m.Rapid ? rapid : feed, a - v, b - v, b + v, a + v);
            }
        }
        Add(paths, feed, "#0056CE"); Add(paths, rapid, "#F3A11D"); Add(paths, plunges, "#8952CC");
        paths.Freeze(); cached = plan; return pathCache = paths;
    }
    void RenderCam()
    {
        if (plan == null) return;
        var j = plan.Job; int n = (int)playhead.Value; var m = plan.Path[Math.Max(0, n - 1)];
        var tip = n == 0 ? m.A : m.A + fraction * (m.B - m.A);
        hint.Visibility = Visibility.Collapsed;
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(119, 128, 140)));
        group.Children.Add(new DirectionalLight(Colors.White, new(-.45, .65, -1)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(130, 145, 164), new(.7, -1, .4)));
        Surface(group, n);
        foreach (var f in j.Clamps) Box(group, f.X, f.Y, 0, f.X + f.W, f.Y + f.H, f.Z, plan.Issues.Any(q => q.Code is "clamp" or "holder") ? "#E04835" : "#DE8840");
        if (pathsVisible) group.Children.Add(Lines());
        double r = j.Diameter / 2, h = j.Holder;
        Cylinder(group, tip, 0, j.Flute, r, r, "#D5A13F"); Cylinder(group, tip, j.Flute, j.Stick - j.Flute, r, r, "#B9C9D4");
        Cylinder(group, tip, j.Stick, h * .17, h * .39, h * .5, "#5A7589"); Cylinder(group, tip, j.Stick + h * .17, h * .36, h * .5, h * .5, "#40566B");
        Cylinder(group, tip, j.Stick + h * .53, h * .05, h * .5, h * .5, "#95AEBE");
        viewport.Children.Clear(); viewport.Children.Add(new ModelVisual3D { Content = group });
        progress.Text = $"{n} / {plan.Path.Count}";
        double t = n == 0 ? 0 : m.EndTime - (1 - fraction) * (m.EndTime - (n > 1 ? plan.Path[n - 2].EndTime : 0));
        legend.Text = $"G54    /    mm\nX  {tip.X - (j.Center ? j.Width / 2 : 0):0.###}     Y  {tip.Y - (j.Center ? j.Height / 2 : 0):0.###}     Z  {tip.Z:0.###}\n{(m.Rapid ? "G0" : "G1")}    {m.Speed:0.##} mm/min";
        status.Text = $"{t:0.#} / {plan.Seconds:0.#} s    ·    {plan.Distance:0.#} mm    ·    " + T("Синьо · подаване     Оранжево · бърз ход     Виолетово · Z", "Blue · feed     Orange · rapid     Violet · Z");
    }
}

