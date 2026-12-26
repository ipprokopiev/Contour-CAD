using Microsoft.Win32;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;

partial class Studio
{
    internal sealed class StartWindow : Window
    {
        readonly Studio ui;
        readonly bool initial;
        readonly DockPanel root = new();
        StackPanel templates, recentArea;
        readonly Button[] tiles = new Button[5];
        readonly TextBlock[] ticks = new TextBlock[5];
        internal readonly TextBox fileBox = new() { MaxLength = 180 };
        internal Button create;
        TextBlock message, details, location, suffix;
        internal ComboBox plane;
        internal string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Contour CAD");
        internal Frame[] Frames;
        internal string ChosenPath;
        internal NewKind? Choice;
        internal NewKind selectedKind;
        int planeIndex;
        bool loading;
        string T(string bg, string en) => ui.L(bg, en);
        Brush Accent => ui.AccentInk;
        Brush CanvasColor => B(ui.dark ? "#191B21" : "#F3F5F9");
        string[] Names => [T("2D скица", "2D sketch"), T("3D детайл", "3D part"), T("Ламарина", "Sheet metal"), T("Рамка", "Frame"), T("3D печат", "3D print")];
        internal StartWindow(Studio studio, bool first)
        {
            ui = studio; initial = first;
            Width = Math.Min(970, SystemParameters.WorkArea.Width - 24);
            Height = Math.Min(727, SystemParameters.WorkArea.Height - 20);
            MinWidth = Math.Min(760, Width); MinHeight = Math.Min(480, Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 14; UseLayoutRounding = true;
            ui.StyleWindow(this); Content = root;
            Closing += (_, e) => e.Cancel = loading;
            Loaded += (_, _) => fileBox.Focus();
            PreviewKeyDown += (_, e) =>
            {
                if (loading || plane?.IsDropDownOpen == true) return;
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) { Browse(); e.Handled = true; }
            };
            fileBox.TextChanged += (_, _) => ValidateName();
            fileBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; if (create.IsEnabled) Create(); } };
            Draw();
        }
        TextBlock Text(string text, double size, Brush ink, bool bold = false) => new()
        {
            Text = text,
            FontSize = size,
            Foreground = ink,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Button ActionButton(string caption, Action action, bool primary = false)
        {
            var b = new Button
            {
                Content = caption,
                Foreground = primary ? Brushes.White : ui.Ink,
                Background = primary ? ui.PrimaryFill : ui.Soft,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(15, 9, 15, 9),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            b.Click += (_, _) => { if (loading) return; try { action(); } catch (Exception ex) { Alert(ex.Message); } };
            return b;
        }
        void Draw()
        {
            Title = T("Начало", "Home") + "   ·   Contour CAD";
            root.Background = Background = CanvasColor; root.Children.Clear(); templates = new(); recentArea = new();
            if (fileBox.Parent is Panel old) old.Children.Remove(fileBox);
            var head = new DockPanel { Background = ui.Paper, LastChildFill = true };
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var language = ActionButton(T("English", "Български"), () =>
            {
                SwitchLanguage();
            });
            language.Background = ui.Soft; language.Foreground = ui.AccentInk; language.FontSize = 13;
            language.Margin = new Thickness(0, 11, 22, 11); DockPanel.SetDock(language, Dock.Right); head.Children.Add(language);
            var theme = ActionButton(ui.dark ? T("Светла тема", "Light mode") : T("Тъмна тема", "Dark mode"), SwitchTheme);
            theme.FontSize = 13; theme.Background = ui.Soft; theme.Margin = new Thickness(0, 11, 8, 11);
            DockPanel.SetDock(theme, Dock.Right); head.Children.Add(theme);
            var mark = Mark(35); mark.Margin = new Thickness(27, 11, 10, 8); head.Children.Add(mark);
            var brand = Text("Contour CAD", 18, ui.Ink, true);
            head.Children.Add(brand);
            var version = Text("0.9.13", 13, ui.Muted); version.Margin = new Thickness(10, 3, 0, 0); head.Children.Add(version);
            var footer = new DockPanel { Margin = new Thickness(25, 10, 25, 11) };
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            var cancel = ActionButton(initial ? T("Изход", "Exit") : T("Отказ", "Cancel"), Close);
            cancel.Background = ui.Paper; DockPanel.SetDock(cancel, Dock.Right); footer.Children.Add(cancel);
            var open = ActionButton(T("Отвори проект…", "Open project…"), Browse);
            open.Background = ui.Paper; open.Foreground = Accent; open.ToolTip = "Ctrl + O";
            DockPanel.SetDock(open, Dock.Left); footer.Children.Add(open);
            var label = Text("Ctrl + O", 12, ui.Muted); label.Margin = new Thickness(10, 0, 0, 0); footer.Children.Add(label);
            var main = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = main, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            main.Children.Add(new Border { Background = ui.Paper, Padding = new Thickness(27, 7, 27, 10), Child = templates });
            var title = Text(T("Какво ще чертаете?", "What would you like to design?"), 27, ui.Ink, true);
            templates.Children.Add(title);
            var choices = new UniformGrid { Rows = 1, Columns = 5, Margin = new Thickness(-5, 15, -5, 9) };
            templates.Children.Add(choices);
            for (int i = 0; i < 5; i++)
            {
                int id = i;
                var tile = tiles[i] = ActionButton("", () => { Select((NewKind)id); fileBox.Focus(); });
                tile.Padding = new Thickness(0); tile.Margin = new Thickness(5, 0, 5, 0);
                tile.HorizontalContentAlignment = HorizontalAlignment.Stretch; tile.VerticalContentAlignment = VerticalAlignment.Stretch;
                var body = new Grid { Height = 94 };
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                stack.Children.Add(ProjectGlyph((NewKind)i));
                var text = Text(Names[i], 14, ui.Ink, true); text.HorizontalAlignment = HorizontalAlignment.Center; text.Margin = new Thickness(0, 5, 0, 0);
                stack.Children.Add(text); body.Children.Add(stack);
                var tick = ticks[i] = Text("\uE73E", 14, Accent, true); tick.FontFamily = new FontFamily("Segoe MDL2 Assets");
                tick.HorizontalAlignment = HorizontalAlignment.Right; tick.VerticalAlignment = VerticalAlignment.Top; tick.Margin = new Thickness(0, 3, 9, 0);
                body.Children.Add(tick);
                tile.Content = new Border { Child = body, CornerRadius = new CornerRadius(8) };
                AutomationProperties.SetName(tile, Names[i]); choices.Children.Add(tile);
            }
            var help = new DockPanel { Height = 34 };
            templates.Children.Add(help);
            plane = new ComboBox { ItemsSource = new[] { "XY", "XZ", "YZ" }, SelectedIndex = planeIndex, Padding = new Thickness(9, 4, 9, 4), Width = 79 };
            AutomationProperties.SetName(plane, T("Равнина", "Plane"));
            DockPanel.SetDock(plane, Dock.Right); help.Children.Add(plane);
            details = Text("", 13, ui.Muted); help.Children.Add(details);
            string fileLabel = T("Име на файла", "File name");
            var nameLabel = Text(fileLabel, 14, ui.Ink, true); nameLabel.Margin = new Thickness(0, 10, 0, 6); templates.Children.Add(nameLabel);
            var row = new DockPanel { Height = 41 }; templates.Children.Add(row);
            create = ActionButton(T("Създай проект", "Create project"), Create, true);
            create.Margin = new Thickness(12, 0, 0, 0); create.Width = 165; DockPanel.SetDock(create, Dock.Right); row.Children.Add(create);
            suffix = Text(".contour9", 14, ui.Muted, true); suffix.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(suffix, Dock.Right); row.Children.Add(suffix);
            fileBox.VerticalContentAlignment = VerticalAlignment.Center; fileBox.Padding = new Thickness(10, 0, 10, 0);
            fileBox.FontSize = 16; fileBox.Foreground = ui.Ink; fileBox.Background = ui.Paper;
            AutomationProperties.SetName(fileBox, fileLabel); row.Children.Add(fileBox);
            var folders = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var change = ActionButton(T("Промени папката…", "Change folder…"), PickDirectory);
            change.Padding = new Thickness(8, 5, 8, 5); change.FontSize = 13; change.Foreground = Accent; change.Background = ui.Paper;
            DockPanel.SetDock(change, Dock.Right); folders.Children.Add(change);
            location = Text("", 13, ui.Muted); ShowFolder(); folders.Children.Add(location);
            templates.Children.Add(folders);
            message = Text("", 13, ui.Muted); message.TextWrapping = TextWrapping.Wrap; message.MinHeight = 22;
            AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
            templates.Children.Add(message);
            recentArea.Margin = new Thickness(27, 15, 27, 3); main.Children.Add(recentArea);
            Select(selectedKind); ValidateName(); ShowRecent();
        }
        void Rebuild()
        {
            Draw();
            if (!IsLoaded) return;
            UpdateLayout();
            FocusManager.SetFocusedElement(this, fileBox);
            fileBox.Focus();
        }
        internal void SwitchTheme()
        {
            planeIndex = plane.SelectedIndex; ui.dark = !ui.dark; ui.StyleWindow(this); Rebuild();
        }
        internal void SwitchLanguage()
        {
            planeIndex = plane.SelectedIndex; ui.en = !ui.en; Rebuild();
        }
        internal void Select(NewKind kind)
        {
            selectedKind = kind;
            string[] subtitles = [
                T("Празна скица. Изберете работна равнина.","Blank sketch. Choose a work plane."),
                T("Правоъгълник 60 × 40 mm, готов за изтегляне. Изберете равнина.","60 × 40 mm rectangle ready to extrude. Choose a plane."),
                T("Редактирайте лист 90 × 100 mm или изберете профил или кутия.","Edit a 90 × 100 mm blank or choose a channel or tray."),
                T("Започнете с правоъгълна рамка от профили и задайте свои размери.","Start with a rectangular frame and edit member dimensions."),
                T("Празна платформа за внос на STL, OBJ или 3MF.","Empty plate for importing STL, OBJ or 3MF.")];
            details.Text = subtitles[(int)kind]; details.ToolTip = details.Text;
            plane.Visibility = kind is NewKind.Sketch or NewKind.Part ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < tiles.Length; i++)
            {
                bool on = i == (int)kind;
                var border = (Border)tiles[i].Content;
                border.BorderBrush = on ? Accent : ui.Line; border.BorderThickness = new Thickness(on ? 2 : 1);
                tiles[i].Background = on ? ui.Selected : ui.Paper; ticks[i].Visibility = on ? Visibility.Visible : Visibility.Hidden;
                AutomationProperties.SetItemStatus(tiles[i], on ? T("Избрано", "Selected") : "");
            }
        }
        void Alert(string text)
        {
            message.Foreground = B(ui.dark ? "#FFB99E" : "#A13E23"); message.Text = text;
        }
        internal void ValidateName()
        {
            if (create == null) return;
            create.IsEnabled = false; fileBox.BorderBrush = ui.FieldLine;
            suffix.Visibility = fileBox.Text.Trim().EndsWith(ProjectFiles.Extension, StringComparison.OrdinalIgnoreCase) ? Visibility.Collapsed : Visibility.Visible;
            var file = ProjectFiles.FileTitle(fileBox.Text);
            if (string.IsNullOrWhiteSpace(fileBox.Text))
            {
                message.Foreground = ui.Muted; message.Text = T("Въведете име, за да създадете файла.", "Enter a name to create the file."); return;
            }
            if (file == null)
            {
                Alert(T("Изберете допустимо име за Windows без път или специални знаци.", "Enter a valid Windows file name without path separators or reserved characters."));
                fileBox.BorderBrush = message.Foreground; return;
            }
            var path = Path.Combine(directory, file);
            if (File.Exists(path) || Directory.Exists(path))
            {
                Alert(T("Името вече е заето в тази папка. Изберете друго име или отворете проекта.", "Name already in use. Choose a different name or open the existing project."));
                fileBox.BorderBrush = message.Foreground; return;
            }
            fileBox.BorderBrush = Accent; create.IsEnabled = true; message.Text = "";
        }
        void ShowFolder()
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            location.Text = directory.StartsWith(docs + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ?
                T("Документи", "Documents") + directory[docs.Length..] : directory;
            location.ToolTip = directory;
        }
        void PickDirectory()
        {
            var picker = new OpenFolderDialog { Title = T("Папка на проекта", "Project folder") };
            if (Directory.Exists(directory)) picker.InitialDirectory = directory;
            if (picker.ShowDialog(this) != true) return;
            directory = picker.FolderName; ShowFolder(); ValidateName(); fileBox.Focus();
        }
        void Create()
        {
            ValidateName(); if (!create.IsEnabled) return;
            var path = Path.Combine(directory, ProjectFiles.FileTitle(fileBox.Text));
            LoadProject(path, selectedKind);
        }
        void Browse()
        {
            var dlg = new OpenFileDialog { Filter = ProjectFiles.Filter, CheckFileExists = true };
            if (dlg.ShowDialog(this) == true) LoadProject(dlg.FileName, null);
        }
        internal async void LoadProject(string path, NewKind? kind)
        {
            if (loading) return;
            if (!initial && ui.Dirty && MessageBox.Show(this, T("Отхвърляне на незаписаните промени?", "Discard unsaved changes?"), "Contour CAD", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            loading = true; root.IsEnabled = false; Cursor = Cursors.Wait;
            message.Foreground = Accent; message.Text = T("Подготовка на проекта…", "Preparing project…"); message.BringIntoView();
            try
            {
                var workPlane = kind is NewKind.Part or NewKind.Sketch ? (Plane)plane.SelectedIndex : Plane.XY;
                Frames = await Task.Run(() => kind.HasValue ? ui.CreateProject(path, kind.Value, workPlane) : ProjectFiles.Read(path, ui.kernel));
                ChosenPath = path; Choice = kind; loading = false; DialogResult = true;
            }
            catch (Exception e)
            {
                string text = e is FileNotFoundException or DirectoryNotFoundException ? T("Файлът липсва. Използвайте „Отвори проект“, за да го намерите.", "File missing. Use Open project to locate it.") :
                    (kind == null ? T("Проектът не се отвори. ", "Could not open project. ") : T("Файлът не беше създаден. ", "Could not create file. ")) + e.Message;
                ValidateName(); Alert(text); message.BringIntoView();
            }
            finally { loading = false; root.IsEnabled = true; Cursor = null; }
        }
        void ShowRecent()
        {
            recentArea.Children.Clear();
            var items = ui.recents.List();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; recentArea.Children.Add(header);
            header.Children.Add(Text(T("Последни проекти", "Recent projects"), 18, ui.Ink, true));
            var note = Text(items.Length == 0 ? T("Още няма история. Опитайте с пример.", "No recent projects yet. Try an example.") : T("Отворете с едно натискане", "Click a preview to open"), 13, ui.Muted);
            note.HorizontalAlignment = HorizontalAlignment.Right; header.Children.Add(note);
            var grid = new UniformGrid { Columns = 4, Margin = new Thickness(-5, 0, -5, 0) }; recentArea.Children.Add(grid);
            if (items.Length == 0)
            {
                foreach (var (id, title) in new[] { ("Enclosure.contour9", T("Вентилиран корпус", "Vented enclosure")), ("Hinge.contour6", T("Шарнир", "Hinge")), ("Bench.contour7", T("Работна маса", "Workbench")), ("PrintKit.contour9", T("Монтажен комплект", "Mounting kit")) })
                {
                    var path = Path.Combine(AppContext.BaseDirectory, "Examples", id);
                    var pic = Path.ChangeExtension(path, ".png");
                    byte[] data = null;
                    try { if (File.Exists(pic) && new FileInfo(pic).Length < 600000) data = File.ReadAllBytes(pic); } catch (IOException) { }
                    Card(grid, path, title, T("Пример", "Example"), data, false);
                }
            }
            else foreach (var item in items)
                {
                    var when = item.UsedUtc.ToLocalTime();
                    string date = when.Date == DateTime.Today ? T("Днес", "Today") + "  " + when.ToString("HH:mm") : when.ToString("dd.MM.yyyy   HH:mm");
                    Card(grid, item.FileName, Path.GetFileNameWithoutExtension(item.FileName), date, item.Preview, true);
                }
        }
        void Card(Panel parent, string path, string title, string subtitle, byte[] image, bool recent)
        {
            var button = ActionButton("", () => LoadProject(path, null));
            button.Padding = new Thickness(0); button.Margin = new Thickness(5, 0, 5, 10); button.Background = ui.Paper;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch; button.VerticalContentAlignment = VerticalAlignment.Stretch;
            button.ToolTip = path; AutomationProperties.SetName(button, title + " " + subtitle);
            var content = new StackPanel();
            var preview = new Grid { Height = 91, Margin = new Thickness(5, 5, 5, 0), Background = ProjectImage.Backdrop() };
            preview.SizeChanged += (_, _) => preview.Clip = new RectangleGeometry(new Rect(preview.RenderSize), 6, 6);
            var picture = ProjectImage.Decode(image);
            if (picture != null) preview.Children.Add(new Image { Source = picture, Stretch = Stretch.Uniform });
            else preview.Children.Add(ui.ToolIcon("Sketch", 40));
            content.Children.Add(preview);
            var label = Text(title, 14, ui.Ink, true); label.Margin = new Thickness(11, 7, 9, 0); content.Children.Add(label);
            var sub = Text(subtitle, 12, ui.Muted); sub.FontWeight = FontWeights.Normal; sub.Margin = new Thickness(11, 2, 9, 8); content.Children.Add(sub);
            button.Content = new Border { Child = content, BorderBrush = ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
            if (recent)
            {
                var menu = new ContextMenu();
                var remove = new MenuItem { Header = T("Премахни от последните", "Remove from recent projects") };
                remove.Click += (_, _) => { try { ui.recents.Forget(path); ShowRecent(); } catch (Exception e) { Alert(e.Message); } };
                menu.Items.Add(remove); button.ContextMenu = menu;
            }
            parent.Children.Add(button);
        }
    }
}
