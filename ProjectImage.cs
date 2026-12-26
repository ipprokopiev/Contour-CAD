using System.Windows.Media.Imaging;

static class ProjectImage
{
    const int W = 416, H = 226;
    static Brush Paint(string hex) => Studio.B(hex);
    internal static Brush Backdrop() => new LinearGradientBrush(Color.FromRgb(230, 239, 247), Color.FromRgb(246, 249, 252), 90);
    internal static byte[] Make(Frame frame)
    {
        var bitmap = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var dc = backdrop.RenderOpen())
        {
            dc.DrawRectangle(Backdrop(), null, new Rect(0, 0, W, H));
            if (frame.Bodies.Length == 0 && !(frame.Plan?.Print?.Items.Length > 0)) DrawSketch(frame.Sketch, dc);
        }
        bitmap.Render(backdrop);
        if (frame.Bodies.Length != 0 || frame.Plan?.Print?.Items.Length > 0) DrawModel(frame, bitmap);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer = new MemoryStream(); png.Save(buffer);
        return buffer.ToArray();
    }
    static void DrawSketch(Sketch sketch, DrawingContext dc)
    {
        var grid = new Pen(Paint("#D9E5EF"), 1);
        for (int i = -12; i <= 12; i++)
        {
            dc.DrawLine(grid, new(W / 2 + i * 20, 0), new(W / 2 + i * 20, H));
            dc.DrawLine(grid, new(0, H / 2 + i * 20), new(W, H / 2 + i * 20));
        }
        var bounds = Rect.Empty;
        foreach (var item in sketch.Items) bounds.Union(item.Bounds);
        if (bounds.IsEmpty) return;
        double scale = Math.Min((W - 60) / Math.Max(bounds.Width, .01), (H - 44) / Math.Max(bounds.Height, .01));
        Point P(Point p) => new(W / 2 + (p.X - bounds.X - bounds.Width / 2) * scale, H / 2 - (p.Y - bounds.Y - bounds.Height / 2) * scale);
        var pen = new Pen(Paint("#086CA9"), 2.6);
        var fill = Paint("#4769B9EA");
        foreach (var e in sketch.Items)
        {
            if (e.Type == ShapeType.Line) dc.DrawLine(pen, P(e.A), P(e.B));
            else if (e.Type == ShapeType.Rectangle) dc.DrawRectangle(fill, pen, new Rect(P(e.A), P(e.B)));
            else dc.DrawEllipse(fill, pen, P(e.A), e.Radius * scale, e.Radius * scale);
        }
    }
    static void DrawModel(Frame frame, RenderTargetBitmap bitmap)
    {
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(101, 111, 125)));
        group.Children.Add(new DirectionalLight(Colors.White, new(-.4, .62, -1)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(118, 138, 159), new(.7, -1, .3)));
        var box = Rect3D.Empty;
        var plan = frame.Plan;
        void Add(MeshGeometry3D mesh, Matrix3D matrix, string color, Body solid = null)
        {
            var mat = new DiffuseMaterial(Paint(color));
            var obj = new GeometryModel3D(mesh, mat) { BackMaterial = mat, Transform = new MatrixTransform3D(matrix) };
            group.Children.Add(obj); box.Union(obj.Bounds);
            if (solid == null) return;
            var b = mesh.Bounds;
            var outline = Studio.OutlineModel(solid, Math.Max(b.SizeX, Math.Max(b.SizeY, b.SizeZ)) * 1.12);
            if (outline != null) { outline.Transform = obj.Transform; group.Children.Add(outline); }
        }
        if (plan?.Print?.Items.Length > 0 && (frame.Op == "Print" || frame.Bodies.Length == 0))
        {
            double left = 0, front = 0, top = 0;
            foreach (var p in plan.Print.Items)
            {
                var data = p.Rotated(p.Source(plan, frame.Bodies));
                var mesh = new MeshGeometry3D { Positions = new Point3DCollection(data.Points()), TriangleIndices = new Int32Collection(data.Faces) };
                var b = mesh.Bounds;
                var m = Matrix3D.Identity;
                if (left > 0 && left + b.SizeX > plan.Print.X + .000001) { left = 0; front = top + plan.Print.Gap; }
                top = Math.Max(top, front + b.SizeY);
                m.Translate(new(left - b.X + p.ShiftX, front - b.Y + p.ShiftY, -b.Z));
                Add(mesh, m, MeshIO.Colors[p.Color]); left += b.SizeX + plan.Print.Gap;
            }
        }
        else if (plan?.Parts.Length > 0)
        {
            var poses = AssemblyModel.Matrices(plan.Parts, plan.Keys);
            var meshes = new Dictionary<int, MeshGeometry3D>();
            for (int i = 0; i < poses.Length; i++)
            {
                int id = Array.IndexOf(plan.Keys, plan.Parts[i].Key);
                var solid = frame.Bodies[id];
                if (!meshes.TryGetValue(id, out var mesh)) meshes[id] = mesh = solid.Mesh();
                Add(mesh, poses[i], i % 2 == 0 ? "#81ACCD" : "#ACBBC7", solid);
            }
        }
        else foreach (var b in frame.Bodies) Add(b.Mesh(), Matrix3D.Identity, "#82B5D9", b);
        if (box.IsEmpty) return;
        var center = box.Location + new Vector3D(box.SizeX, box.SizeY, box.SizeZ) * .5;
        var view = new Vector3D(.78, -1.14, .86); view.Normalize();
        var right = Vector3D.CrossProduct(new(0, 0, 1), view); right.Normalize();
        var up = Vector3D.CrossProduct(view, right);
        double Extent(Vector3D d) => Math.Abs(d.X) * box.SizeX + Math.Abs(d.Y) * box.SizeY + Math.Abs(d.Z) * box.SizeZ;
        double width = Math.Max(.01, Math.Max(Extent(right), Extent(up) * W / H) * 1.17);
        var camera = new OrthographicCamera(center + view * width * 3, -view, up, width) { NearPlaneDistance = .00001, FarPlaneDistance = width * 7 };
        var viewport = new Viewport3D { Camera = camera };
        viewport.Children.Add(new ModelVisual3D { Content = group });
        viewport.Measure(new Size(W, H)); viewport.Arrange(new Rect(0, 0, W, H)); viewport.UpdateLayout();
        bitmap.Render(viewport);
    }
    internal static ImageSource Decode(byte[] data)
    {
        if (data == null || data.Length == 0 || data.Length > 600000) return null;
        try
        {
            using var stream = new MemoryStream(data);
            var image = new BitmapImage();
            image.BeginInit(); image.StreamSource = stream; image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = W; image.EndInit(); image.Freeze();
            return image;
        }
        catch (Exception) { return null; }
    }
}
