using Microsoft.Win32;
using System.Windows.Media.Imaging;

class Workbench : Window
{
    protected readonly Studio app;
    protected readonly DockPanel root = new();
    protected readonly WrapPanel tools = new() { Margin = new Thickness(9, 6, 9, 6) };
    protected readonly TextBlock status = new() { Padding = new Thickness(13, 6, 13, 6), TextWrapping = TextWrapping.Wrap };
    protected readonly StackPanel options = new() { Margin = new Thickness(12, 5, 12, 10) };
    protected bool running;
    protected string T(string bg, string en) => app.en ? en : bg;
    protected static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    protected Brush PanelColor => app.Paper;
    protected Brush TextColor => app.Ink;
    protected Brush Accent => app.AccentInk;
    protected void Docked(UIElement child, Dock side) { DockPanel.SetDock(child, side); root.Children.Add(child); }
    protected Workbench(Studio studio, string title)
    {
        app = studio; Title = "Contour CAD   0.9.17    /    " + title;
        Width = Math.Min(1380, SystemParameters.WorkArea.Width); Height = Math.Min(880, SystemParameters.WorkArea.Height);
        MinWidth = 950; MinHeight = 590; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        app.StyleWindow(this); Content = root; root.Background = Background = app.Soft; FontSize = 13;
        Docked(new Border { Background = PanelColor, Child = tools, BorderBrush = app.Line, BorderThickness = new Thickness(0, 0, 0, 1) }, Dock.Top);
        var mark = Studio.Mark(28); mark.Margin = new Thickness(4, 2, 8, 2); tools.Children.Add(mark);
        tools.Children.Add(new TextBlock { Text = title, FontSize = 16, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = TextColor, FontWeight = FontWeights.SemiBold });
        status.Foreground = app.Muted;
        status.Background = app.Soft; Docked(status, Dock.Bottom);
        Docked(new ScrollViewer { Background = PanelColor, Content = options, Width = 284, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Right);
        Closing += (_, e) => e.Cancel = running;
    }
    protected Button Tool(Panel panel, string caption, Action action, bool primary = false)
    {
        var b = new Button { Content = caption, Background = primary ? app.PrimaryFill : app.Soft, Foreground = primary ? Brushes.White : TextColor, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 13, BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(2), Cursor = Cursors.Hand };
        Studio.Accessible(b, caption); b.Click += (_, _) => { try { action(); } catch (Exception ex) { Error(ex); } };
        panel.Children.Add(b); return b;
    }
    protected void Error(Exception ex) => MessageBox.Show(this, ex.Message, "Contour CAD", MessageBoxButton.OK, MessageBoxImage.Warning);
    protected void Heading(string text, Panel parent = null)
    {
        (parent ?? options).Children.Add(new TextBlock { Text = text, Foreground = TextColor, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 10, 0, 5), TextWrapping = TextWrapping.Wrap });
    }
    protected ComboBox Choice(string[] names, int index = 0, Panel parent = null)
    {
        var b = new ComboBox { ItemsSource = names, SelectedIndex = index, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(2), Foreground = TextColor };
        (parent ?? options).Children.Add(b); return b;
    }
    protected TextBox Field(string text, Panel panel = null, int width = 0)
    {
        var f = new TextBox { Text = text, MaxLength = 80, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(2), Foreground = TextColor, Background = PanelColor, BorderBrush = app.FieldLine };
        if (width > 0) f.Width = width; (panel ?? options).Children.Add(f); return f;
    }
    protected void Save(string ext, string title, byte[] content)
    {
        var f = new SaveFileDialog { FileName = string.Concat(title.Split(Path.GetInvalidFileNameChars())), Filter = ext.ToUpperInvariant() + "|*." + ext, DefaultExt = "." + ext };
        if (f.ShowDialog(this) == true) { Kernel.Atomic(f.FileName, content); status.Text = f.FileName; }
    }
    protected async void Compute(object request, Action<Result> done, Action<Exception> rejected = null)
    {
        if (running) return;
        running = true; root.IsEnabled = false; Cursor = Cursors.Wait;
        status.Text = T("Изчисляване…", "Computing…");
        try
        {
            var result = await Task.Run(() => app.kernel.Run(request));
            status.Text = ""; running = false; done(result);
        }
        catch (Exception e) { status.Text = e.Message; if (rejected != null) rejected(e); else Error(e); }
        finally { running = false; root.IsEnabled = true; Cursor = null; }
    }
}

record SheetSettings(int Paper, int Scale, string Title, string Number, string Revision, string Note, bool Hidden, bool Section, bool Dimensions, bool Bom, bool Portrait, bool First);
class DrawingWindow : Workbench
{
    readonly ComboBox source, paper, scale;
    readonly TextBox title, number, revision, note;
    readonly CheckBox hidden, dimensions, section, bom, portrait, first;
    internal SheetSettings Settings => new(paper.SelectedIndex, scale.SelectedIndex, title.Text, number.Text, revision.Text, note.Text, hidden.IsChecked == true, section.IsChecked == true, dimensions.IsChecked == true, bom?.IsChecked == true, portrait.IsChecked == true, first.IsChecked == true);
    readonly Image sheet = new() { Stretch = Stretch.Uniform, Margin = new Thickness(14) };
    readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly Occurrence[] parts;
    readonly double spread;
    double zoom = 1;
    public DrawingWindow(Studio studio, string name, Occurrence[] instances = null, double explode = 0, SheetSettings saved = null) : base(studio, studio.en ? "Drawing" : "Чертеж")
    {
        parts = instances; spread = explode;
        Tool(tools, T("Обнови изгледа", "Update preview"), () => Generate(), true);
        Tool(tools, "↓  PDF", () => Generate("pdf")); Tool(tools, "↓  DXF", () => Generate("dxf"));
        Tool(tools, "−", () => Zoom(zoom / 1.35)); Tool(tools, "+", () => Zoom(zoom * 1.35)); Tool(tools, T("Побери", "Fit"), () => Zoom(1));
        Tool(tools, T("✓  Запази настройките", "✓  Keep settings"), () => Generate("keep"), true);
        Tool(tools, T("Затвори", "Close"), Close);
        Heading(T("ИЗТОЧНИК", "SOURCE"));
        source = Choice(parts != null ? [T("Сглобка · текуща позиция", "Assembly · current pose")] : [T("Всички тела", "All bodies"), .. Enumerable.Range(1, app.bodies.Length).Select(i => T("Тяло ", "Body ") + i)], parts != null ? 0 : app.active + 1);
        Heading(T("ЛИСТ   /   МАЩАБ", "SHEET   /   SCALE"));
        var row = new StackPanel { Orientation = Orientation.Horizontal }; options.Children.Add(row);
        paper = Choice(["A4", "A3", "A2", "A1", "A0"], 0, row); paper.Width = 82;
        scale = Choice([T("Автоматично", "Automatic"), "5:1", "2:1", "1:1", "1:2", "1:4", "1:5", "1:10", "1:20", "1:50", "1:100"], 0, row); scale.Width = 142;
        CheckBox Option(string label, bool value)
        {
            var box = new CheckBox { Content = label, IsChecked = value, Foreground = TextColor, Margin = new Thickness(3, 8, 2, 2) };
            options.Children.Add(box); return box;
        }
        portrait = Option(T("Портретна ориентация", "Portrait orientation"), false);
        first = Option(T("Първи метод на проектиране", "First-angle projection"), false);
        hidden = Option(T("Скрити ръбове", "Hidden edges"), true);
        dimensions = Option(T("Габарити и диаметри", "Overall sizes and diameters"), true);
        section = Option(T("Разрез A–A през средата по Y", "Section A–A at midpoint of Y"), false);
        if (parts != null) bom = Option(T("Спецификация в PDF", "Parts list in PDF"), true);
        Heading(T("НАИМЕНОВАНИЕ", "TITLE")); title = Field(string.IsNullOrEmpty(name) ? T("Детайл", "Part") : name);
        Heading(T("НОМЕР   /   РЕВИЗИЯ", "NUMBER   /   REVISION"));
        var ids = new StackPanel { Orientation = Orientation.Horizontal }; options.Children.Add(ids);
        number = Field("CAD-001", ids, 160); revision = Field("A", ids, 64);
        Heading(T("ЗАБЕЛЕЖКА", "NOTE")); note = Field("");
        Heading(T("Размерите са в mm. DXF следва мащаба на листа. За детайл в реален размер изберете 1:1.", "Dimensions in mm. DXF follows the sheet scale. Choose 1:1 for actual size."));
        if (saved != null)
        {
            paper.SelectedIndex = Math.Clamp(saved.Paper, 0, paper.Items.Count - 1); scale.SelectedIndex = Math.Clamp(saved.Scale, 0, scale.Items.Count - 1);
            title.Text = saved.Title; number.Text = saved.Number; revision.Text = saved.Revision; note.Text = saved.Note;
            hidden.IsChecked = saved.Hidden; section.IsChecked = saved.Section; dimensions.IsChecked = saved.Dimensions;
            portrait.IsChecked = saved.Portrait; first.IsChecked = saved.First;
            if (bom != null) bom.IsChecked = saved.Bom;
        }
        root.Children.Add(scroll); scroll.Content = sheet;
        Loaded += (_, _) => Generate();
    }
    void Zoom(double factor)
    {
        zoom = Math.Clamp(factor, 1, 6);
        scroll.HorizontalScrollBarVisibility = scroll.VerticalScrollBarVisibility = zoom == 1 ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        sheet.Width = zoom == 1 ? double.NaN : Math.Max(1, scroll.ActualWidth - 48) * zoom;
    }
    internal object Request()
    {
        double[] ratios = [0, 5, 2, 1, .5, .25, .2, .1, .05, .02, .01];
        var poses = parts != null ? AssemblyModel.Poses(parts, app.design.Keys, spread) : AssemblyModel.Poses(app.design.Keys.Select((k, i) => new Occurrence(k, "#" + i)).Where((p, i) => source.SelectedIndex == 0 || i == source.SelectedIndex - 1).ToArray(), app.design.Keys);
        return new { op = "Drawing", portrait = portrait.IsChecked == true, first = first.IsChecked == true, data = app.bodies.Select(b => b.Data), poses, en = app.en, paper = (string)paper.SelectedItem, scale = ratios[scale.SelectedIndex], hidden = hidden.IsChecked == true, section = section.IsChecked == true, dimensions = dimensions.IsChecked == true, title = title.Text, note = note.Text, number = number.Text, revision = revision.Text, date = DateTime.Today.ToString("yyyy-MM-dd"), bom = bom?.IsChecked == true ? AssemblyModel.Bom(parts) : [] };
    }
    internal void Preview(Result r)
    {
        using var buffer = new MemoryStream(Convert.FromBase64String(r.Preview));
        var png = new BitmapImage(); png.BeginInit(); png.CacheOption = BitmapCacheOption.OnLoad; png.StreamSource = buffer; png.EndInit(); sheet.Source = png;
        status.Text = paper.Text + "    /    " + r.Scale + "    ·    mm     /    " + (first.IsChecked == true ? T("Първи метод", "First angle") : T("Трети метод", "Third angle")) + T("    ·    Преглед на първа страница", "    ·    First page preview");
    }
    void Generate(string format = "")
    {
        Compute(Request(), r => { Preview(r); if (format == "keep") { DialogResult = true; return; } if (format != "") Save(format, number.Text, Convert.FromBase64String(format == "pdf" ? r.Pdf : r.Dxf)); });
    }
}
