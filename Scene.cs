using System.Windows.Shapes;
partial class Studio
{
    double yaw = -.785, pitch = .615, zoom = 1, span;
    Vector3D pan;
    Rect3D bounds;
    MeshGeometry3D[] meshes = [];
    Body[] displayed = [];
    readonly Dictionary<GeometryModel3D, int> picks = new();
    readonly OrthographicCamera camera = new() { UpDirection = new(0, 0, 1), NearPlaneDistance = .00001, FarPlaneDistance = 1e8 };
    readonly Canvas cube = new() { Width = 134, Height = 136, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10) };
    bool outlines = true;
    readonly EdgeLayer sceneEdges = new();
    readonly Canvas axes = new() { Width = 92, Height = 92, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10), IsHitTestVisible = false };
    void Navigation()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var dock = new Border
        {
            Child = row,
            Background = Paper,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(4, 1, 4, 1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 14)
        };
        void Key(string s, Action exec) { var b = Btn(row, s, exec); b.Padding = new Thickness(7, 4, 7, 4); b.FontSize = 12; b.Background = Paper; }
        Key("−", () => { zoom = Math.Min(15, zoom * 1.25); Orbit(); });
        Key("+", () => { zoom = Math.Max(.015, zoom * .8); Orbit(); });
        Key(L("Отгоре", "Top"), () => View(-Math.PI / 2, 1.57079));
        Key(L("Отпред", "Front"), () => View(-Math.PI / 2, 0));
        Key(L("Отдясно", "Right"), () => View(0, 0));
        Key("ISO", () => View(-.785, .615));
        stage.Children.Add(axes); stage.Children.Add(dock);
    }
    internal bool TestPick()
    {
        var v = (Viewport3D)((Grid)stage.Children[0]).Children[1];
        Point p = new(v.ActualWidth / 2, v.ActualHeight / 2 - 35);
        if (VisualTreeHelper.HitTest(v, p) is not RayMeshGeometry3DHitTestResult hit || hit.ModelHit is not GeometryModel3D gm || !picks.TryGetValue(gm, out int i)) return false;
        int face = Array.FindIndex(bodies[i].Faces, f => hit.VertexIndex1 >= f.Start && hit.VertexIndex1 < f.End);
        if (face < 0 || ((MeshGeometry3D)gm.Geometry).Positions != meshes[i].Positions) return false;
        picked = face; ShowScene(false); return Picked != null;
    }
    void ShowScene(bool fit)
    {
        if (bodies.Length == 0) { ShowSketch(); return; }
        model = true; board.Reset(); stage.Children.Clear();
        if (ground.Parent is Panel old) old.Children.Remove(ground);
        stage.Background = StagePaint;
        if (displayed != bodies) { displayed = bodies; meshes = bodies.Select(b => b.Mesh()).ToArray(); }
        bounds = Rect3D.Empty;
        for (int i = 0; i < meshes.Length; i++) if (!hidden.Contains(i)) bounds.Union(meshes[i].Bounds);
        span = Math.Max(.001, Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ)));
        picks.Clear(); sceneEdges.Reset();
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(96, 105, 121)));
        group.Children.Add(new DirectionalLight(Colors.White, new(-.45, .65, -1)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(134, 148, 164), new(.7, -1, .4)));
        for (int i = 0; i < bodies.Length; i++)
        {
            if (hidden.Contains(i)) continue;
            var mat = new MaterialGroup();
            mat.Children.Add(new DiffuseMaterial(B(i == active ? (dark ? "#97BCD5" : "#A3C3DB") : "#B5C0CD")));
            mat.Children.Add(new SpecularMaterial(B("#586877"), 28));
            var obj = new GeometryModel3D(meshes[i], mat); picks[obj] = i; group.Children.Add(obj);
            if (i == active && Picked != null) Highlight(group, i);
            if (outlines) DrawEdges(sceneEdges.Group, i, false);
            if (i == active && edges.Count > 0) DrawEdges(group, i, true);
        }
        var view = new Viewport3D { Camera = camera, IsHitTestVisible = false };
        view.Children.Add(new ModelVisual3D { Content = group });
        sceneEdges.Attach(view);
        var panel = new Grid { Background = Brushes.Transparent, Focusable = true };
        panel.Children.Add(ground); panel.Children.Add(view); stage.Children.Add(panel); stage.Children.Add(annotations); stage.Children.Add(cube); Navigation();
        int hotBody = -1, hotFace = -1;
        var hover = new Model3DGroup(); group.Children.Add(hover);
        Point last = new(), first = new(), pointer = new(); bool moving = false;
        // A high-polling mouse can deliver many events between two visible frames.
        // Accumulate all deltas but perform only the latest camera/hover update.
        bool pending = false, navigation = false;
        void Flush(object sender, EventArgs args)
        {
            if (!pending) return;
            CompositionTarget.Rendering -= Flush;
            pending = false;
            if (!model || panel.Parent != stage) return;
            if (navigation) Orbit();
            else if (panel.IsMouseOver && !panel.IsMouseCaptured && !sceneEdges.Moving) Hover(pointer);
        }
        void Schedule(bool changeCamera)
        {
            navigation = changeCamera || (pending && navigation);
            if (pending) return;
            pending = true;
            CompositionTarget.Rendering += Flush;
        }
        panel.Unloaded += (_, _) => { CompositionTarget.Rendering -= Flush; pending = false; };
        panel.MouseDown += (_, e) =>
        {
            Flush(null, null); sceneEdges.Restore(); panel.Focus(); first = last = e.GetPosition(panel);
            if (e.ChangedButton == MouseButton.Right)
            {
                SceneMenu(); return;
            }
            moving = e.ChangedButton == MouseButton.Middle && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            panel.CaptureMouse();
        };
        void ClearHover() { foreach (var child in hover.Children.OfType<GeometryModel3D>()) picks.Remove(child); hover.Children.Clear(); hotFace = hotBody = -1; status.Text = Hint(); }
        panel.LostMouseCapture += (_, _) => { Flush(null, null); sceneEdges.Restore(); };
        panel.MouseLeave += (_, _) => ClearHover();
        void Hover(Point point)
        {
            if (VisualTreeHelper.HitTest(view, point) is RayMeshGeometry3DHitTestResult h && h.ModelHit is GeometryModel3D g && picks.TryGetValue(g, out var bodyId) && ((MeshGeometry3D)g.Geometry).Positions == meshes[bodyId].Positions)
            {
                int f = Array.FindIndex(bodies[bodyId].Faces, x => h.VertexIndex1 >= x.Start && h.VertexIndex1 < x.End);
                if (f == hotFace && bodyId == hotBody) return;
                ClearHover();
                if (f >= 0)
                {
                    hotFace = f; hotBody = bodyId;
                    var info = bodies[bodyId].Faces[f];
                    status.Text = BodyName(bodyId) + "   /   " + L("Стена ", "Face ") + (f + 1) + (info.Kind == "plane" ? L("   ·   Равнинна", "   ·   Planar") : info.Kind == "cylinder" ? $"   ·   Ø {2 * info.Radius:0.###} mm" : "");
                    if ((bodyId != active || picked != f) && meshes[bodyId].TriangleIndices.Count < 150000)
                    {
                        var geo = DisplayGeometry.Face(bodies[bodyId], info, meshes[bodyId].Positions);
                        var obj = new GeometryModel3D(geo, new DiffuseMaterial(B("#59C7F4FF")));
                        var delta = -camera.LookDirection; delta.Normalize();
                        obj.Transform = new TranslateTransform3D(delta * (span * .00008));
                        picks[obj] = bodyId; hover.Children.Add(obj);
                    }
                }
            }
            else if (hotFace != -1) ClearHover();
        }
        panel.MouseMove += (_, e) =>
        {
            if (!panel.IsMouseCaptured)
            {
                pointer = e.GetPosition(panel); Schedule(false); return;
            }
            if (hotFace != -1) ClearHover();
            sceneEdges.Navigate();
            var p = e.GetPosition(panel);
            if (moving)
            {
                var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection); right.Normalize();
                var up = Vector3D.CrossProduct(right, camera.LookDirection); up.Normalize();
                pan += (-(p.X - last.X) * right + (p.Y - last.Y) * up) * (camera.Width / Math.Max(1, stage.ActualWidth));
            }
            else
            {
                yaw -= (p.X - last.X) * .009; pitch = pitch + (p.Y - last.Y) * .009;
            }
            last = p; Schedule(true);
        };
        panel.MouseUp += (_, e) =>
        {
            panel.ReleaseMouseCapture(); var p = e.GetPosition(panel);
            if (e.ChangedButton != MouseButton.Left || (p - first).Length > 3) return;
            if (VisualTreeHelper.HitTest(view, p) is RayMeshGeometry3DHitTestResult hit &&
                hit.ModelHit is GeometryModel3D gm && picks.TryGetValue(gm, out var id))
            {
                if (active != id) { command = ""; edges.Clear(); active = id; }
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) edges.Clear();
                int edge = Nearest(bodies[id], hit.PointHit, 9 * camera.Width / Math.Max(1, stage.ActualWidth));
                if (command is "Shell" or "Thread" or "FaceSketch") edge = -1;
                picked = edge >= 0 || ((MeshGeometry3D)gm.Geometry).Positions != meshes[id].Positions ? -1 : Array.FindIndex(bodies[id].Faces, f => hit.VertexIndex1 >= f.Start && hit.VertexIndex1 < f.End);
                if (edge >= 0 && !edges.Add(edge)) edges.Remove(edge);
                if (command == "FaceSketch" && Picked?.Kind == "plane") { FaceSketch(); return; }
                ShowScene(false);
            }
        };
        panel.MouseWheel += (_, e) => { if (hotFace != -1) ClearHover(); sceneEdges.Navigate(true); zoom = Math.Clamp(zoom * Math.Pow(.86, e.Delta / 120d), .015, 15); Schedule(true); };
        panel.SizeChanged += (_, _) => { if (model) { calculateFit = true; Orbit(); } };
        if (fit) View(-.785, .615); else Orbit();
        Refresh();
    }
    static int Nearest(Body b, Point3D p, double tolerance)
    {
        int hit = -1;
        for (int i = 0; i < b.Edges.Length; i++)
        {
            var a = b.Edges[i];
            for (int j = 3; j < a.Length; j += 3)
            {
                var start = new Point3D(a[j - 3], a[j - 2], a[j - 1]); var v = new Point3D(a[j], a[j + 1], a[j + 2]) - start;
                if (v.LengthSquared < 1e-20) continue;
                double t = Math.Clamp(Vector3D.DotProduct(p - start, v) / v.LengthSquared, 0, 1);
                var distance = (p - (start + t * v)).Length;
                if (distance < tolerance) { tolerance = distance; hit = i; }
            }
        }
        return hit;
    }
    void DrawEdges(Model3DGroup scene, int id, bool highlight)
    {
        var obj = EdgeModel(id, highlight, span);
        if (obj == null) return;
        picks[obj] = id; scene.Children.Add(obj);
    }
    internal GeometryModel3D EdgeModel(int id, bool highlight, double span)
    {
        return OutlineModel(bodies[id], span, highlight ? edges : null);
    }
    internal static GeometryModel3D OutlineModel(Body body, double span, HashSet<int> selectedEdges = null)
    {
        bool highlight = selectedEdges != null;
        var m = DisplayGeometry.For(body).Outline(body, span, selectedEdges);
        if (m == null) return null;
        var mat = new DiffuseMaterial(B(highlight ? "#FF9800" : "#233D53"));
        return new GeometryModel3D(m, mat) { BackMaterial = mat };
    }
    bool calculateFit = true; double baseWidth = 100;
    void View(double a, double b) { yaw = a; pitch = b; zoom = 1; pan = new(); calculateFit = true; Orbit(); }
    void Orbit()
    {
        var v = new Vector3D(Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch));
        camera.Position = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2) + pan + v * (span * 4);
        camera.LookDirection = -v; camera.UpDirection = CameraUp(v,yaw);
        var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection); right.Normalize();
        var up = Vector3D.CrossProduct(right, camera.LookDirection); up.Normalize();
        double Extent(Vector3D axis) => Math.Abs(axis.X) * bounds.SizeX + Math.Abs(axis.Y) * bounds.SizeY + Math.Abs(axis.Z) * bounds.SizeZ;
        double ratio = stage.ActualWidth / Math.Max(1, stage.ActualHeight);
        if (calculateFit) { baseWidth = Math.Max(Extent(right) * (measure ? 1.46 : 1.32), Extent(up) * (measure ? 1.64 : 1.44) * Math.Max(1, ratio)); calculateFit = false; }
        camera.Width = Math.Max(.001, baseWidth * zoom);
        DrawGround(v); Dimensions3D(right, up, v); Cube(v);
    }
    void Cube(Vector3D v) => NavCube(v, cube, yaw, pitch, camera, View, (a,b) => { sceneEdges.Navigate(true); yaw = a; pitch = b; Orbit(); });
}
