using System.Windows.Media.Imaging;
static partial class Tests
{
    static void ModalTests()
    {
        var root = Directory.GetCurrentDirectory();
        var ui = new Studio { testing = true, recents = new RecentProjects(Path.Combine(root, "ui.json")) };
        try
        {
            Studio.StartWindow Run(Action<Studio.StartWindow> action, bool ok)
            {
                var dlg = new Studio.StartWindow(ui, true) { directory = root, Opacity = 0, ShowInTaskbar = false };
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                timer.Tick += (_, _) => { timer.Stop(); if (dlg.IsVisible) dlg.Close(); };
                dlg.Loaded += (_, _) => dlg.Dispatcher.BeginInvoke(new Action(() => action(dlg)));
                timer.Start(); var result = dlg.ShowDialog(); timer.Stop();
                Check((result == true) == ok);
                return dlg;
            }
            var cancel = Run(x => x.Close(), false); Check(cancel.ChosenPath == null);
            var project = Run(x =>
            {
                x.plane.IsDropDownOpen = true; x.UpdateLayout();
                Check(x.plane.Template.FindName("PART_Popup", x.plane) is System.Windows.Controls.Primitives.Popup { IsOpen: true });
                x.plane.SelectedIndex = 1; x.plane.IsDropDownOpen = false;
                x.SwitchLanguage(); x.SwitchTheme(); x.SwitchLanguage();
                Check(x.plane.SelectedIndex == 1);
                Check(ui.dark);
                Check(FocusManager.GetFocusedElement(x) == x.fileBox);
                Check(!x.IsActive || x.fileBox.IsKeyboardFocused);
                x.fileBox.Text = "Нов проект";
                x.create.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }, true);
            Check(File.Exists(project.ChosenPath)); Check(project.Frames.Last().Sketch.Plane == Plane.XZ);
            ui.Adopt(project.Frames, project.ChosenPath);
            Check(ui.recents.List().Single().FileName == project.ChosenPath);
            var existing = Run(x => x.LoadProject(ui.recents.List().Single().FileName, null), true);
            Check(existing.ChosenPath == project.ChosenPath && existing.Choice == null);
            var missing = Run(x =>
            {
                x.LoadProject(Path.Combine(root, "missing.contour9"), null);
                var finish = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                finish.Tick += (_, _) => { finish.Stop(); x.Close(); }; finish.Start();
            }, false);
            Check(missing.ChosenPath == null);
        }
        finally { ui.kernel.Dispose(); }
    }
    static void StartTests()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), "Home");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "recent.json");
        var ui = new Studio { testing = true, recents = new RecentProjects(file) };
        var k = ui.kernel;
        void RenderHome(Studio.StartWindow dialog, string name, int w = 946, int h = 668)
        {
            var surface = (FrameworkElement)dialog.Content;
            surface.Measure(new Size(w, h)); surface.Arrange(new Rect(0, 0, w, h)); surface.UpdateLayout();
            var img = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            img.Render(surface); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(img));
            using var f = File.Create(name + ".png"); png.Save(f);
        }
        try
        {
            Check(ui.recents.List().Length == 0);
            var dialog = new Studio.StartWindow(ui, true) { directory = root };
            Check(!dialog.create.IsEnabled);
            Check(Studio.StartWindow.Modes.SequenceEqual(new[]{NewKind.Sketch,NewKind.Part,NewKind.Sheet}));
            RenderHome(dialog, "Welcome");
            Check(ui.Icon is BitmapFrame { PixelWidth: 512 } && dialog.Icon == ui.Icon);
            Check(dialog.create.Style != null && dialog.fileBox.Style != null);
            dialog.fileBox.Text = "Основа"; dialog.Select(NewKind.Part); dialog.SwitchTheme();
            Check(ui.dark && dialog.fileBox.Text == "Основа" && dialog.selectedKind == NewKind.Part && dialog.create.IsEnabled);
            Check(dialog.Resources["Surface"] == ui.Paper && dialog.fileBox.Foreground == ui.Ink);
            dialog.SwitchTheme(); Check(!ui.dark && dialog.Resources["Surface"] == ui.Paper);
            dialog.fileBox.Text = "ABC"; dialog.SwitchLanguage(); Check(ui.en && dialog.fileBox.Text == "ABC"); dialog.SwitchLanguage(); Check(!ui.en);
            foreach (string bad in new[] { "", "  ", ".contour9", "..", "a/part", @".\file", "LPT3.dxf", "aux", "Con", "x.", "bad:name", "A*B" })
            {
                dialog.fileBox.Text = bad; Check(!dialog.create.IsEnabled);
            }
            Check(ProjectFiles.FileTitle("Корпус.contour9") == "Корпус.contour9");
            Check(ProjectFiles.FileTitle("Монтаж.01") == "Монтаж.01.contour9");
            foreach (var kind in Enum.GetValues<NewKind>())
            {
                var path = Path.Combine(root, kind + ".contour9");
                dialog.Select(kind); dialog.fileBox.Text = kind.ToString();
                Check(dialog.create.IsEnabled);
                var frames = ui.CreateProject(path, kind, kind == NewKind.Sketch ? Plane.XZ : Plane.XY);
                var loaded = ProjectFiles.Read(path, k);
                Check(loaded.Length == 1 && loaded[0].Op == frames[0].Op);
                if (kind == NewKind.Print) Check(loaded[0].Plan.Print.Items.Length == 0);
                if (kind == NewKind.Part) Check(loaded[0].Sketch.Outline(0).Length == 4);
                if (kind == NewKind.Sheet || kind == NewKind.Frame) Check(loaded[0].Bodies.Length > 0);
                if (kind == NewKind.Sketch) Check(loaded[0].Sketch.Plane == Plane.XZ);
                Check(loaded[0].Sketch.SketchOnly==(kind==NewKind.Sketch));
                dialog.ValidateName(); Check(!dialog.create.IsEnabled);
                var before = File.ReadAllBytes(path);
                try { ui.CreateProject(path, kind, Plane.XY); throw new Exception("overwrite"); } catch (IOException) { }
                Check(before.SequenceEqual(File.ReadAllBytes(path)));
            }
            ui.LoadDoc(Sketch.Empty with {SketchOnly=true});
            Check(ui.Only2D);
            Render(ui,"SketchEmpty.png");
            void Draw2D(ShapeType tool,Point p,params Key[] keys)
            {
                ui.SetTool(tool);ui.board.Down(ui.board.Screen(p));
                foreach(var key in keys)Check(ui.board.InputKey(key));
                Check(ui.board.InputKey(Key.Enter));
            }
            Draw2D(ShapeType.Rectangle,new(-40,-20),Key.D8,Key.D0,Key.Tab,Key.D4,Key.D0);
            Check(ui.doc.Items[0].Delta==new Vector(80,40));
            Draw2D(ShapeType.Circle,new(),Key.D2,Key.D0);
            Check(ui.doc.Items[1].Radius==10);
            Draw2D(ShapeType.Line,new(-40,-20),Key.D2,Key.D5,Key.Tab,Key.D3,Key.D0);
            Check(Math.Abs(ui.doc.Items[2].Delta.Y-12.5)<.001);
            Draw2D(ShapeType.Circle,new(1,-20),Key.D5);
            Check(ui.doc.Items.Last().A==new Point(0,-20));
            Draw2D(ShapeType.Circle,new(0,11),Key.D4);
            Check(ui.doc.Items.Last().A==new Point(0,10));
            ui.SetTool(null);Render(ui,"SketchOnly.png");
            var sketch = Sketch.Empty.Add(new(ShapeType.Rectangle, new(-40, -20), new(40, 20)))
                .Add(new(ShapeType.Circle, new(), new(12, 0)));
            var first = Path.Combine(root, "Планка.contour9");
            ui.LoadDoc(sketch); ui.WriteProject(first);
            var oldPreview = ui.recents.List().Single().Preview;
            Check(ProjectImage.Decode(oldPreview) != null);
            ui.Commit(sketch.Add(new(ShapeType.Circle, new(27, 0), new(33, 0))), 2);
            ui.WriteProject(first);
            Check(!ui.recents.List().Single().Preview.SequenceEqual(oldPreview));
            foreach (string id in new[] { "Enclosure.contour9", "Hinge.contour6", "Bench.contour7", "PrintKit.contour9", "MeshOnly.contour9" })
            {
                string example = Path.Combine(AppContext.BaseDirectory, "Examples", id);
                var frames = ProjectFiles.Read(example, k);
                var bytes = ProjectImage.Make(frames.Last());
                File.WriteAllBytes("thumb-" + Path.ChangeExtension(id, ".png"), bytes);
                Check(bytes.Length > 1200 && ProjectImage.Decode(bytes) != null);
                ui.Adopt(frames, example);
                Check(ui.recents.List()[0].FileName == example);
            }
            ui.recents.Forget(Path.Combine(AppContext.BaseDirectory, "Examples", "MeshOnly.contour9"));
            ui.Adopt(ProjectFiles.Read(first, k), first);
            Check(new RecentProjects(file).List().Length == 5 && ui.recents.List()[0].FileName == first);
            var display = new Studio.StartWindow(ui, true);
            display.fileBox.Text = "Нов корпус"; display.Select(NewKind.Sheet);
            RenderHome(display, "Recent");
            display.SwitchLanguage(); display.SwitchTheme();
            RenderHome(display, "Recent-dark");
            RenderHome(display, "Compact", 750, 495);
            Check(ui.dark && ui.en && display.selectedKind == NewKind.Sheet && display.fileBox.Text == "Нов корпус");
            var items = ui.recents.List();
            foreach (var p in items) ui.recents.Forget(p.FileName);
            Check(File.Exists(first) && ui.recents.List().Length == 0);
            for (int i = 0; i < 18; i++) ui.recents.Remember(Path.Combine(root, "Missing-" + i + ".contour9"), oldPreview);
            Check(ui.recents.List().Length == 12);
            ui.recents.Remember(Path.Combine(root, "MISSING-8.contour9"), oldPreview);
            Check(ui.recents.List().Count(e => e.FileName.EndsWith("-8.contour9")) == 1);
            try { ProjectFiles.Read(ui.recents.List()[0].FileName, k); throw new Exception("Missing"); } catch (FileNotFoundException) { Check(true); }
            File.WriteAllText(file, "[invalid");
            Check(ui.recents.List().Length == 0);
            ui.recents.Remember(first, oldPreview); Check(ui.recents.List().Length == 1);
        }
        finally { k.Dispose(); }
    }
}
