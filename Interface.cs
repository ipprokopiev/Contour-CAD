using System.Windows.Automation;
using System.Windows.Media.Imaging;

partial class Studio
{
    internal Brush Paper => B(dark ? "#23252B" : "#FFFFFF");
    internal Brush Soft => B(dark ? "#31343C" : "#EFF1F6");
    internal Brush Ink => B(dark ? "#F5F6FA" : "#171B26");
    internal Brush Muted => B(dark ? "#BBC2D1" : "#545E71");
    internal Brush Line => B(dark ? "#434955" : "#DCE0E8");
    internal Brush Selected => B(dark ? "#203F67" : "#DFEEFF");
    internal Brush AccentInk => B(dark ? "#80BFFF" : "#005BC4");
    internal Brush PrimaryFill => B(dark ? "#0965D6" : "#0665DA");
    internal Brush FieldLine => B(dark ? "#606978" : "#BDC5D1");
    internal Brush StagePaint => new LinearGradientBrush(dark ? Color.FromRgb(28, 30, 37) : Color.FromRgb(227, 233, 243),
        dark ? Color.FromRgb(48, 53, 64) : Color.FromRgb(250, 251, 253), 90);

    static readonly Lazy<BitmapFrame> Logo = new(() =>
        BitmapFrame.Create(new Uri("pack://application:,,,/Contour;component/Assets/Contour.png"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
    internal static Image Mark(int size) => new Image { Source = Logo.Value, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
    internal void StyleWindow(Window w)
    {
        if (w.Icon == null)
        {
            w.Icon = Logo.Value;
            w.UseLayoutRounding = true;
            w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            w.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Contour;component/Controls.xaml", UriKind.Relative) });
        }
        w.Foreground = Ink;
        var r = w.Resources;
        if (ReferenceEquals(r["Surface"], Paper)) return;
        r["Surface"] = Paper; r["TextInk"] = Ink; r["ControlEdge"] = FieldLine; r["Tint"] = Selected;
        r["Primary"] = PrimaryFill; r["FocusInk"] = SystemParameters.HighContrast ? SystemColors.HighlightBrush : AccentInk;
        r["Quiet"] = Muted; r["Layer"] = Soft;
    }
    internal static void Accessible(Control control, string label)
    {
        AutomationProperties.SetName(control, label);
    }
}
