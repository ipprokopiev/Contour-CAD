using System.Diagnostics;
using System.Windows.Media.Imaging;

partial class Studio
{
    internal bool EdgesMoving => sceneEdges.Moving;
    internal double ViewWidth => camera.Width;
    internal void Wheel(int delta) => stage.Children[0].RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.MouseWheelEvent });
    internal void VerifyViewport(Action<bool> check)
    {
        testing = true; outlines = true; measure = true;
        var frames = Project.Read(Path.Combine(AppContext.BaseDirectory, "Examples", "Enclosure.contour9"), kernel);
        LoadFrames(frames, "Enclosure.contour9"); ShowScene(true);
        layout.Measure(new Size(1200, 740)); layout.Arrange(new Rect(0, 0, 1200, 740)); layout.UpdateLayout();
        var body = bodies[0];
        check(body.Mesh().IsFrozen && ReferenceEquals(body.Mesh(), meshes[0]));
        var outline = OutlineModel(body, span);
        check(outline.Geometry.IsFrozen && outline.Geometry == OutlineModel(body, span).Geometry);
        check(outline.Geometry != OutlineModel(body, span * 2).Geometry);
        int edge = Array.FindIndex(body.Edges, e => e.Length > 3);
        check(OutlineModel(body, span, [edge])?.Geometry != null);
        check(OutlineModel(body, span, []) == null);
        int total = 0;
        foreach (var face in body.Faces)
        {
            var subset = DisplayGeometry.Face(body, face, meshes[0].Positions);
            check(subset.TriangleIndices.All(j => j >= face.Start && j < face.End));
            total += subset.TriangleIndices.Count;
        }
        check(total == body.Indices.Length);
        var controller = (CubeState)cube.Tag;
        View(0,0);
        var width = camera.Width;
        foreach (var delta in new Vector[]{ new(0,75),new(0,150),new(0,225),new(0,300),new(300,0) })
        {
            controller.Drag(0,0,delta);
            check(Math.Abs(Vector3D.DotProduct(camera.LookDirection,camera.UpDirection)) < 1e-8 && camera.UpDirection.Length > .999);
            check(camera.Width == width && Math.Abs(camera.UpDirection.Z-Math.Cos(delta.Y*Math.Tau/300))<1e-8);
        }
        check((camera.LookDirection + new Vector3D(1,0,0)).Length < 1e-8);
        var cubeHome = cube.Children[^1];
        var label = dimensionLabels[0];
        check(sceneEdges.Heavy);
        sceneEdges.Navigate(); check(sceneEdges.Moving);
        View(0, 0); View(.6, .4);
        check(cubeHome == cube.Children[^1] && label == dimensionLabels[0]);
        sceneEdges.Restore(); check(!sceneEdges.Moving);
        sceneEdges.Navigate(true); ShowScene(false);
        check(!sceneEdges.Moving && sceneEdges.Heavy);
        outlines = false; ShowScene(false); sceneEdges.Navigate();
        check(!sceneEdges.Heavy && !sceneEdges.Moving);
        outlines = true; ShowScene(false); check(sceneEdges.Heavy);
    }

    // Same scene, viewport and deterministic camera path for comparing release builds.
    internal void BenchmarkView()
    {
        testing = true;
        var log = new List<string>();
        void MeasureCase(string label, int count, Action<int> step)
        {
            for (int i = 0; i < 3; i++) step(i);
            double[] times = new double[5], bytes = new double[5];
            for (int batch = 0; batch < times.Length; batch++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < count; i++) step(i);
                times[batch] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / count;
                bytes[batch] = (GC.GetAllocatedBytesForCurrentThread() - before) / count;
            }
            Array.Sort(times); Array.Sort(bytes);
            log.Add($"{label} {times[2]:F4} ms {bytes[2]} B");
        }
        void LayoutFrame()
        {
            layout.Measure(new Size(1200, 740)); layout.Arrange(new Rect(0, 0, 1200, 740)); layout.UpdateLayout();
        }
        try
        {
            foreach (var file in new[] { "Enclosure.contour9", "Thread-M10.contour5" })
            {
                LoadFrames(Project.Read(Path.Combine(AppContext.BaseDirectory, "Examples", file), kernel), file);
                ShowScene(true); LayoutFrame();
                log.Add($"{file} {bodies.Sum(b => b.Indices.Length / 3)} triangles");
                MeasureCase("Orbit + layout", 40, i => { yaw = -.8 + i * .014; pitch = .53 + i * .003; Orbit(); LayoutFrame(); });
                MeasureCase("Zoom + layout", 40, i => { zoom = .89 + i * .006; Orbit(); LayoutFrame(); });
                zoom = 1;
                MeasureCase("Rebuild + layout", 4, i => { ShowScene(false); LayoutFrame(); });
                var bitmap = new RenderTargetBitmap(1200, 740, 96, 96, PixelFormats.Pbgra32);
                MeasureCase("Orbit + layout + software render", 4, i => { yaw = -.8 + i * .014; Orbit(); LayoutFrame(); bitmap.Render(layout); });
                sceneEdges.Navigate();
                MeasureCase("In motion + software render", 4, i => { yaw = -.8 + i * .014; Orbit(); LayoutFrame(); bitmap.Render(layout); });
                sceneEdges.Restore();
                File.WriteAllLines("report.txt", log);
            }
        }
        finally { kernel.Dispose(); }
    }
}
