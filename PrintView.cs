partial class PrintWindow
{
    readonly Grid host = new() { ClipToBounds = true };
    readonly EdgeLayer displayEdges = new();
    readonly Viewport3D scene = new() { IsHitTestVisible = false };
    readonly OrthographicCamera cam = new() { NearPlaneDistance = .01, FarPlaneDistance = 1e8, UpDirection = new(0, 0, 1) };
    readonly Canvas cube = new() { Width = 134, Height = 136, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(5) };
    readonly Dictionary<GeometryModel3D, int> hits = new();
    double yaw = -1.05, pitch = .83;
    Point3D focus;
    bool zoomPart;
    void InitScene()
    {
        root.Children.Add(host);
        host.Background = app.StagePaint;
        scene.Camera = cam; host.Children.Add(scene); host.Children.Add(cube);
        var nav = new WrapPanel { Background = PanelColor, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) };
        host.Children.Add(nav);
        Tool(nav, "ISO", () => View(-1.05, .83)); Tool(nav, "XY", () => View(-Math.PI / 2, 1.57079));
        Tool(nav, T("Обект", "Object"), () => Fit(true)); Tool(nav, T("Платформа", "Plate"), () => Fit(false));
        Point prev = default;
        host.MouseDown += (_, e) =>
        {
            if (cube.IsMouseOver || nav.IsMouseOver) return;
            displayEdges.Restore(); prev = e.GetPosition(host);
            if (e.ChangedButton == MouseButton.Left)
            {
                if (VisualTreeHelper.HitTest(scene, prev) is RayMeshGeometry3DHitTestResult h && h.ModelHit is GeometryModel3D model && hits.TryGetValue(model, out int id))
                {
                    try { Pick(id); } catch (Exception ex) { Error(ex); }
                }
            }
            else host.CaptureMouse();
        };
        host.LostMouseCapture += (_, _) => displayEdges.Restore();
        host.MouseUp += (_, _) => host.ReleaseMouseCapture();
        host.MouseMove += (_, e) =>
        {
            if (!host.IsMouseCaptured) return;
            displayEdges.Navigate();
            var now = e.GetPosition(host); var d = now - prev; prev = now;
            if (e.MiddleButton == MouseButtonState.Pressed)
            {
                var right = Vector3D.CrossProduct(cam.LookDirection, cam.UpDirection); right.Normalize();
                var up = Vector3D.CrossProduct(right, cam.LookDirection); up.Normalize();
                focus += (-d.X * right + d.Y * up) * (cam.Width / Math.Max(1, host.ActualWidth));
            }
            else { yaw += d.X * .009; pitch = pitch + d.Y * .009; }
            Look();
        };
        host.MouseWheel += (_, e) => { displayEdges.Navigate(true); cam.Width = Math.Clamp(cam.Width * Math.Pow(1.13, -e.Delta / 120.0), .01, 1e7); };
        host.SizeChanged += (_, _) => Fit(zoomPart);
    }
    void View(double a, double b) { yaw = a; pitch = b; Fit(zoomPart); }
    void Look()
    {
        var v = new Vector3D(Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch));
        double eye = Math.Max(120, 4 * Math.Max(plan.Job.X, Math.Max(plan.Job.Y, plan.Job.Z)));
        cam.NearPlaneDistance = eye * .01; cam.FarPlaneDistance = eye * 5;
        cam.Position = focus + v * eye; cam.LookDirection = -v;
        app.NavCube(v, cube, yaw, pitch, cam, View, (a,b) => { yaw = a; pitch = b; Look(); });
    }
    void Fit(bool one)
    {
        if (plan == null) return; zoomPart = one && Selected;
        var j = plan.Job; double h = plan.Parts.Select(p => p.Check.Bounds.SizeZ).DefaultIfEmpty(0).Max();
        var box = new Rect3D(0, 0, 0, j.X, j.Y, h);
        if (zoomPart) { var b = Current.Check.Bounds; box = new(Current.Foot.X, Current.Foot.Y, 0, b.SizeX, b.SizeY, b.SizeZ); }
        focus = new(box.X + box.SizeX / 2, box.Y + box.SizeY / 2, box.Z + box.SizeZ * .36);
        double width = Math.Abs(Math.Sin(yaw)) * box.SizeX + Math.Abs(Math.Cos(yaw)) * box.SizeY;
        double height = Math.Abs(Math.Sin(pitch)) * (Math.Abs(Math.Cos(yaw)) * box.SizeX + Math.Abs(Math.Sin(yaw)) * box.SizeY) + Math.Abs(Math.Cos(pitch)) * box.SizeZ;
        cam.Width = Math.Max(1, Math.Max(width * 1.14, height * 1.32 * host.ActualWidth / Math.Max(1, host.ActualHeight))); Look();
    }
    static void Quad(MeshGeometry3D m, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        int n = m.Positions.Count;
        m.Positions.Add(a); m.Positions.Add(b); m.Positions.Add(c); m.Positions.Add(d);
        foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(n + i);
    }
    void RenderScene()
    {
        scene.Children.Clear(); hits.Clear(); displayEdges.Reset();
        var g = new Model3DGroup();
        g.Children.Add(new AmbientLight(Color.FromRgb(90, 103, 116)));
        g.Children.Add(new DirectionalLight(Colors.White, new(-.45, .65, -1)));
        g.Children.Add(new DirectionalLight(Color.FromRgb(93, 110, 132), new(.9, -.35, .4)));
        void Add(MeshGeometry3D mesh, string color, int id = -1, bool detail = false)
        {
            if (mesh.Positions.Count == 0) return;
            mesh.Freeze(); var mat = new MaterialGroup(); mat.Children.Add(new DiffuseMaterial(Paint(color)));
            if (id >= 0) mat.Children.Add(new SpecularMaterial(Paint("#344459"), 23));
            mat.Freeze(); var obj = new GeometryModel3D(mesh, mat) { BackMaterial = mat }; (detail ? displayEdges.Group : g).Children.Add(obj);
            if (id >= 0) hits[obj] = id;
        }
        double x = plan.Job.X, y = plan.Job.Y, step = Math.Max(x, y) > 580 ? 50 : Math.Max(x, y) < 100 ? 5 : 10;
        double w = Math.Max(x, y) * .00089;
        void Panel(double a, double b, double X, double Y, double z, string color)
        {
            var m = new MeshGeometry3D(); Quad(m, new(a, b, z), new(X, b, z), new(X, Y, z), new(a, Y, z)); Add(m, color);
        }
        Panel(-2, -2, x + 2, y + 2, -.25, "#243748"); Panel(0, 0, x, y, -.15, "#354A5D");
        var lines = new MeshGeometry3D();
        for (double i = 0; i < x; i += step) Quad(lines, new(i - w, 0, -.08), new(i + w, 0, -.08), new(i + w, y, -.08), new(i - w, y, -.08));
        for (double i = 0; i < y; i += step) Quad(lines, new(0, i - w, -.08), new(x, i - w, -.08), new(x, i + w, -.08), new(0, i + w, -.08));
        Add(lines, "#617485"); Panel(0, 0, x, w * 6, -.01, "#E86342"); Panel(0, 0, w * 6, y, -.01, "#49BF8E");
        for (int i = 0; i < plan.Parts.Count; i++)
        {
            var item = plan.Parts[i]; var c = item.Check;
            var meshes = new[] { new MeshGeometry3D(), new MeshGeometry3D(), new MeshGeometry3D(), new MeshGeometry3D() };
            bool conflict = plan.Outside.Contains(i) || plan.Clash.Contains(i);
            for (int t = 0; t < c.Mesh.Count; t++)
            {
                var m = meshes[conflict || c.Bad.Contains(t) ? 3 : c.Thin.Contains(t) ? 2 : c.Overhang.Contains(t) ? 1 : 0];
                for (int k = 0; k < 3; k++)
                {
                    m.TriangleIndices.Add(m.Positions.Count); m.Positions.Add(c.V[c.F[3 * t + k]] + item.Delta);
                }
            }
            Add(meshes[0], MeshIO.Colors[item.Part.Color], i); Add(meshes[1], "#F19724", i); Add(meshes[2], "#AE5FE2", i); Add(meshes[3], "#E13E36", i);
            var edges = new MeshGeometry3D();
            foreach (var pair in c.Creases.Concat(c.Open))
            {
                var a = c.V[pair.a] + item.Delta; var b = c.V[pair.b] + item.Delta;
                var dir = b - a; dir.Normalize();
                var u = Vector3D.CrossProduct(dir, Math.Abs(dir.Z) < .9 ? new(0, 0, 1) : new Vector3D(1, 0, 0));
                u.Normalize(); u *= Math.Min(w, Math.Max(c.Bounds.SizeX, Math.Max(c.Bounds.SizeY, c.Bounds.SizeZ)) * .006);
                var v = Vector3D.CrossProduct(dir, u);
                Quad(edges, a - u, a + u, b + u, b - u);
                Quad(edges, a - v, a + v, b + v, b - v);
            }
            Add(edges, "#1C4056", i, true);
            if (i == at)
            {
                var f = item.Foot; double pad = w * 9;
                double a = f.Left - pad, b = f.Top - pad, X = f.Right + pad, Y = f.Bottom + pad;
                Panel(a, b, X, b + 2 * w, -.03, "#4EC6F7"); Panel(a, Y, X, Y + 2 * w, -.03, "#4EC6F7");
                Panel(a, b, a + 2 * w, Y, -.03, "#4EC6F7"); Panel(X, b, X + 2 * w, Y, -.03, "#4EC6F7");
            }
        }
        scene.Children.Add(new ModelVisual3D { Content = g }); displayEdges.Attach(scene); Fit(zoomPart);
    }
}
