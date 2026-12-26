using System.Windows.Shapes;
partial class Studio
{
    internal sealed partial class Pull
    {
        internal readonly Grid Host = new() { ClipToBounds = true, Focusable = true };
        readonly Canvas overlay = new() { ClipToBounds = true };
        readonly Canvas nav = new() { Width = 134, Height = 136, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10) };
        readonly OrthographicCamera eye = new() { NearPlaneDistance = .0001, FarPlaneDistance = 1e8, UpDirection = new(0, 0, 1) };
        readonly Model3DGroup parts = new();
        readonly Dictionary<int, Model3DGroup> originals = [];
        double az = -Math.PI / 4, el = .62, extent = 100;
        Point3D focus;
        Vector3D right, up;
        bool fitted, drag;
        Point previous, anchor;
        Vector along;
        double initial;
        MouseButton button;
        internal double Scale => Math.Max(1, Host.ActualWidth) / eye.Width;
        Vector Project(Vector3D v) => new(Vector3D.DotProduct(v, right), -Vector3D.DotProduct(v, up));
        Point Screen(Point3D p) => new Point(Host.ActualWidth / 2, Host.ActualHeight / 2) + Scale * Project(p - focus);
        internal Vector Axis(Sketch s) => Project(s.World(new(), 1) - s.World(new(), 0));
        internal static double DragValue(Vector delta, Vector axis, double initial, double scale, bool fine)
        {
            double move = Vector.Multiply(delta, axis) / (Math.Max(.0001, axis.LengthSquared) * scale);
            return Math.Clamp(Math.Round(initial + move, fine ? 2 : 1), -10000, 10000);
        }
        void InitView()
        {
            Host.Background = ui.StagePaint;
            var view = new Viewport3D { Camera = eye, IsHitTestVisible = false };
            var scene = new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(112, 121, 138)));
            scene.Children.Add(new DirectionalLight(Colors.White, new(-.45, .65, -1)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(114, 136, 155), new(.8, -1, .3)));
            scene.Children.Add(parts);
            view.Children.Add(new ModelVisual3D { Content = scene });
            Host.Children.Add(view); Host.Children.Add(overlay); Host.Children.Add(nav);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
            };
            Host.Children.Add(new Border { Child = row, Background = ui.Paper, Padding = new Thickness(4, 1, 4, 1), BorderBrush = ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) });
            ui.Btn(row, "ISO", () => { az = -Math.PI / 4; el = .62; Fit(); });
            ui.Btn(row, T("Побери", "Fit"), Fit);
            ui.Btn(row, "−", () => Zoom(1.2)); ui.Btn(row, "+", () => Zoom(1 / 1.2));
            Host.SizeChanged += (_, _) => Fit();
            Host.MouseWheel += (_, e) => { if (!drag) Zoom(e.Delta > 0 ? .85 : 1 / .85); e.Handled = true; };
            Host.MouseDown += (_, e) =>
            {
                if (dimension.IsMouseOver || nav.IsMouseOver || row.IsMouseOver || drag) return;
                Host.Focus(); previous = e.GetPosition(Host); button = e.ChangedButton;
                if (button == MouseButton.Left)
                {
                    if (e.OriginalSource is not FrameworkElement item || item.Tag is not int id) return;
                    BeginDrag(id, previous);
                }
                else if (button is not (MouseButton.Middle or MouseButton.Right)) return;
                Host.CaptureMouse(); e.Handled = true;
            };
            Host.MouseMove += (_, e) =>
            {
                if (!Host.IsMouseCaptured) return;
                var point = e.GetPosition(Host); var delta = point - previous; previous = point;
                if (drag) MoveDrag(point, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                else
                {
                    if (button == MouseButton.Right || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    {
                        az -= delta.X * .011; el = el + delta.Y * .011;
                    }
                    else focus += (-delta.X * right + delta.Y * up) / Scale;
                    Camera();
                }
            };
            Host.MouseUp += (_, e) => { if (Host.IsMouseCaptured && e.ChangedButton == button) Host.ReleaseMouseCapture(); };
            Host.LostMouseCapture += (_, _) => { if (drag && !stopped) FinishDrag(); };
        }
        internal void BeginDrag(int id, Point point)
        {
            fromProfile=false;
            drag = true; anchor = point; initial = distance;
            if (id >= 0 && plane != null)
            {
                plane.SelectedIndex = id;
                initial = 0;
            }
            along = Axis(Current);
            if (along.Length < .16) along = new Vector(.707, -.707);
        }
        internal void MoveDrag(Point point, bool fine)
        {
            if(fromProfile && (point-anchor).Length<5)return;
            fromProfile=false;
            var value = DragValue(point - anchor, along, initial, Scale, fine);
            if (value == 0) value = .01;
            height.Text = value.ToString("0.##");
        }
        internal void FinishDrag()
        {
            drag = false;
            if (!double.IsFinite(start + distance)) return;
            var end = Screen(Current.World(center, start + distance));
            if (end.X < 60 || end.Y < 60 || end.X > Host.ActualWidth - 60 || end.Y > Host.ActualHeight - 60) Fit();
            else Draw();
        }
        void Zoom(double factor) { eye.Width = Math.Clamp(eye.Width * factor, .005, 500000); Camera(); }
        internal void Fit()
        {
            if (Host.ActualWidth < 1 || Host.ActualHeight < 1 || !double.IsFinite(distance + start)) return;
            var box = Rect3D.Empty;
            var sketch = Current;
            var fitPoints=regions==null ? loop : Enumerable.Range(0,regions.Length).SelectMany(RegionPoints);
            foreach (var p in fitPoints) { box.Union(sketch.World(p, start)); box.Union(sketch.World(p, start + distance)); }
            for (int i = 0; i < solids.Length; i++) if (!ui.hidden.Contains(i))
                {
                    var a = solids[i].Bounds; box.Union(new Point3D(a[0], a[1], a[2])); box.Union(new Point3D(a[3], a[4], a[5]));
                }
            extent = Math.Max(.01, Math.Max(box.SizeX, Math.Max(box.SizeY, box.SizeZ)));
            focus = box.Location + new Vector3D(box.SizeX, box.SizeY, box.SizeZ) * .5;
            fitted = true; Basis();
            double Span(Vector3D v) => Math.Abs(v.X) * box.SizeX + Math.Abs(v.Y) * box.SizeY + Math.Abs(v.Z) * box.SizeZ;
            eye.Width = Math.Max(.01, Math.Max(Span(right) * 1.5, Span(up) * Host.ActualWidth / Math.Max(60, Host.ActualHeight - 145) * 1.18));
            Camera();
        }
        void Basis()
        {
            var v = new Vector3D(Math.Cos(az) * Math.Cos(el), Math.Sin(az) * Math.Cos(el), Math.Sin(el));
            right = new(-Math.Sin(az), Math.Cos(az), 0); up = Vector3D.CrossProduct(v, right);
            eye.LookDirection = -v; eye.Position = focus + v * (extent * 5 + eye.Width);
        }
        void Camera()
        {
            Basis();
            ui.NavCube(-eye.LookDirection, nav, az, el, eye, (a, b) => { az = a; el = b; Fit(); }, (a,b) => { az = a; el = b; Camera(); });
            Draw();
        }
        Model3DGroup Solid(Body b, string color)
        {
            var group = new Model3DGroup();
            var mat = new DiffuseMaterial(B(color));
            group.Children.Add(new GeometryModel3D(b.Mesh(), mat) { BackMaterial = mat });
            var a = b.Bounds;
            var outline = OutlineModel(b, Math.Max(a[3] - a[0], Math.Max(a[4] - a[1], a[5] - a[2])) * .59);
            if (outline != null) group.Children.Add(outline);
            return group;
        }
        MeshGeometry3D ghostMesh;
        // Remap the last exact prism to the current sketch basis during the drag.
        void Ghost()
        {
            if (ghostMesh == null) return;
            var sk = Current;
            var o = lastSketch.World(new(), lastStart);
            var u = lastSketch.World(new(1, 0), lastStart) - o;
            var v = lastSketch.World(new(0, 1), lastStart) - o;
            var n = Vector3D.CrossProduct(u, v);
            Point3D Map(Point3D p)
            {
                var d = p - o;
                return sk.World(new(Vector3D.DotProduct(d, u), Vector3D.DotProduct(d, v)), start + Vector3D.DotProduct(d, n) * distance / lastHeight);
            }
            var origin = Map(new());
            var x = Map(new(1, 0, 0)) - origin; var y = Map(new(0, 1, 0)) - origin; var z = Map(new(0, 0, 1)) - origin;
            var matrix = new Matrix3D(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, origin.X, origin.Y, origin.Z, 1);
            var mat = new DiffuseMaterial(B("#65" + Tint[1..]));
            parts.Children.Add(new GeometryModel3D(ghostMesh, mat) { BackMaterial = mat, Transform = new MatrixTransform3D(matrix) });
        }
        void RestoreSolids()
        {
            parts.Children.Clear();
            for (int i = 0; i < solids.Length; i++)
            {
                if (ui.hidden.Contains(i)) continue;
                if (!originals.TryGetValue(i, out var group)) originals.Add(i, group = Solid(solids[i], "#A8BBCB"));
                parts.Children.Add(group);
            }
        }
        void ShowResult(int[] ids)
        {
            parts.Children.Clear();
            foreach (var (i, obj) in originals)
                if (!ids.Contains(i)) parts.Children.Add(Hits[i] > 0 && Mode == "Extrude" ? Solid(solids[i], "#E5B572") : obj);
            foreach (var b in Result) parts.Children.Add(Solid(b, Mode switch
            {
                "Join" => "#6AC7AC",
                "Cut" => "#A1BED2",
                "Intersect" => "#BBA5EE",
                _ => "#70B9EF"
            }));
        }
        void Line2(Point a, Point b, Brush stroke, double width, int? id = null)
        {
            overlay.Children.Add(new System.Windows.Shapes.Line
            {
                X1 = a.X,
                Y1 = a.Y,
                X2 = b.X,
                Y2 = b.Y,
                Stroke = stroke,
                StrokeThickness = width,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = id != null,
                Tag = id,
                Cursor = Cursors.Hand
            });
        }
        void Chip(Point p, string text, string bg, int? id = null)
        {
            var item = new Border
            {
                Background = B(bg),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 3, 7, 3),
                Tag = id,
                IsHitTestVisible = id != null,
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    Foreground = Brushes.White,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    IsHitTestVisible = false
                }
            };
            item.Measure(new Size(400, 60));
            Canvas.SetLeft(item, Math.Clamp(p.X - item.DesiredSize.Width / 2, 4, Math.Max(4, Host.ActualWidth - item.DesiredSize.Width - 4)));
            Canvas.SetTop(item, Math.Clamp(p.Y - item.DesiredSize.Height / 2, 4, Math.Max(4, Host.ActualHeight - item.DesiredSize.Height - 4)));
            overlay.Children.Add(item);
        }
        void Arrow(Point a, Vector dir, string color, int id, string label, bool big)
        {
            if (dir.Length < .16) dir = new Vector(.707, -.707);
            dir.Normalize(); var side = new Vector(-dir.Y, dir.X);
            var tip = a + dir * (big ? 49 : 55); var neck = tip - dir * (big ? 18 : 12); double w = big ? 11 : 7;
            Line2(a, neck, B(color), big ? 10 : 4, id);
            if (big) Line2(a, neck, Brushes.White, 6, id);
            overlay.Children.Add(new Polygon
            {
                Points = new() { neck + side * w, tip, neck - side * w },
                Fill = big ? Brushes.White : B(color),
                Stroke = B(color),
                StrokeThickness = 2,
                Tag = id,
                Cursor = Cursors.Hand
            });
            Line2(a, tip, Brushes.Transparent, 18, id);
            if(!big) Chip(tip+dir*17,label,color,id);
            else
            {
                var p=tip+side*64;
                dimension.Margin=new Thickness(Math.Clamp(p.X-44,4,Math.Max(4,Host.ActualWidth-94)),Math.Clamp(p.Y-16,4,Math.Max(4,Host.ActualHeight-40)),0,0);
                dimension.Visibility=Visibility.Visible;
            }
        }
        void Draw()
        {
            overlay.Children.Clear();
            if (!fitted || !double.IsFinite(distance + start)) return;
            var sk = Current;
            var near = loop.Select(p => Screen(sk.World(p, start))).ToArray();
            var far = loop.Select(p => Screen(sk.World(p, start + distance))).ToArray();
            var color = B(Tint);
            void Ring(Point[] points, bool front)
            {
                overlay.Children.Add(new Polygon
                {
                    Points = new PointCollection(points),
                    Stroke = color,
                    StrokeThickness = front ? 2 : 1.5,
                    StrokeDashArray = front ? null : new DoubleCollection { 4, 3 },
                    Fill = front ? B((Result.Length == 0 ? "#54" : "#21") + Tint[1..]) : Brushes.Transparent,
                    IsHitTestVisible = front,
                    Tag = -1,
                    Cursor = Cursors.Hand
                });
            }
            if(regions!=null)
            {
                DrawProfiles(sk);
                if(selectedRegions.Length==0){dimension.Visibility=Visibility.Collapsed;return;}
                if(distance!=0) foreach(int i in selectedRegions)
                {
                    var path=new PathGeometry { FillRule=FillRule.EvenOdd };
                    foreach(var contour in regions[i])
                    {
                        var pts=contour.Select(p=>Screen(sk.World(new Point(p[0],p[1]),start+distance))).ToArray();
                        path.Figures.Add(new PathFigure(pts[0],[new PolyLineSegment(pts.Skip(1),true)],true));
                    }
                    overlay.Children.Add(new System.Windows.Shapes.Path { Data=path,Stroke=color,StrokeThickness=1.5,Fill=B("#30047ED2"),IsHitTestVisible=false,Tag=-1,Cursor=Cursors.Hand });
                }
            }
            else
            {
            Ring(near, false);
            int every = original.Items[profile].Type == ShapeType.Circle ? 32 : Math.Max(1, near.Length / 40);
            for (int i = 0; i < near.Length; i += every) Line2(near[i], far[i], color, 1);
            Ring(far, true);
            }
            var basePt = Screen(sk.World(center, start)); var end = Screen(sk.World(center, start + distance));
            Line2(basePt, end, color, 2);
            var dir = Axis(sk);
            if (dir.Length < .16) dir = new(.707, -.707);
            Arrow(end, dir * (distance<0 ? -1 : 1), Tint, -1, distance.ToString("0.##") + " mm", true);
            if (plane != null)
            {
                Point origin = new(91, Host.ActualHeight - 99);
                foreach (var (id, name, c) in new[] { (2, "X", "#BD4036"), (1, "Y", "#197F52"), (0, "Z", "#106CB5") })
                {
                    var axis = Axis(original with { Plane = (Plane)id }) * (id == 1 ? -1 : 1);
                    if (axis.Length < .16) axis = new Vector(.707, -.707) * (id == 1 ? -1 : 1);
                    Arrow(origin, axis, c, id, name, false);
                }
            }
            Chip(new Point(79, 24), sk.Axes + "   /   " + Caption(Mode), Tint);
        }
    }
}
