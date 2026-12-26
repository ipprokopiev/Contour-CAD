partial class Studio
{
    // One 48-unit drawing space keeps all five templates optically aligned.
    static Image ProjectGlyph(NewKind kind)
    {
        var art = new DrawingGroup();
        void Face(string path, string top, string bottom = null)
        {
            Brush fill = bottom == null ? B(top) : new LinearGradientBrush(((SolidColorBrush)B(top)).Color, ((SolidColorBrush)B(bottom)).Color, 70);
            art.Children.Add(new GeometryDrawing(fill, null, Geometry.Parse(path)));
        }
        Face("M0 0 H48 V48 H0Z", "#00000000");
        switch (kind)
        {
            case NewKind.Sketch:
                Face("M9 8 H33 Q38 8 38 13 V38 Q38 43 33 43 H9 Q4 43 4 38 V13 Q4 8 9 8Z", "#55C7FF", "#0863EC");
                Face("M10 15H27V17H10Z M10 22H20V24H10Z M10 29H15V31H10Z", "#BDE8FF");
                Face("M16 35L18 26 38 6 45 13 25 33Z", "#194F9C");
                Face("M17 33L19 25 38 6 45 12 25 31Z", "#FFF1A9", "#FFA31B");
                Face("M35 9 L39 5Q41 3 43 5L46 8Q48 10 46 12L42 15Z", "#FF815B", "#F84E31");
                Face("M17 33 L19 26 25 31Z", "#FFF3D1");
                break;
            case NewKind.Part:
                Face("M4 13L24 2 44 13 24 25Z", "#83DBFF", "#3FA7FF");
                Face("M4 13L24 24 24 46 4 35Z", "#339BFF", "#1354E4");
                Face("M24 24L44 13 44 35 24 46Z", "#1461E4", "#1535A8");
                Face("M14 13 A10 5.3 0 1 1 34 13 A10 5.3 0 1 1 14 13Z", "#123CBA", "#127EEA");
                Face("M4 13L24 23 44 13 25 25 24 46 23 25Z", "#9DE6FF");
                break;
            case NewKind.Sheet:
                Face("M3 16L18 7 18 27 3 36Z", "#92EBE3", "#17B1BA");
                Face("M3 32L18 23 31 30 45 22 45 27 31 36 18 29 3 38Z", "#038789", "#095C79");
                Face("M3 32L18 23 31 30 17 39Z", "#6DDAD6", "#27ABCA");
                Face("M17 39L31 30 31 13 45 5 45 27 17 44Z", "#31CED1", "#047896");
                Face("M17 22L31 13 31 34 17 42Z", "#95F1E3", "#2BC0B6");
                break;
            case NewKind.Frame:
                Face("M21 7H26V29H21Z M4 14H9V35L4 33Z M39 14H44V33L39 36Z M21 22H27V45H21Z", "#9778FE", "#5830BD");
                Face("F0 M4 13L24 2 44 13 24 25Z M12 13L24 7 36 13 24 20Z", "#CBB6FF", "#8257F8");
                Face("M4 13L24 24 44 13V18L24 29 4 18Z", "#8750FA", "#5226B0");
                break;
            case NewKind.Print:
                Face("M3 35L24 25 45 35V38L24 47 3 38Z", "#FD8B38", "#D3431C");
                Face("M3 35L24 25 45 35 24 44Z", "#FFD780", "#FF9320");
                Face("M22 18H26V34H22Z", "#FB5B20");
                Face("M10 3H38V14L29 23H19L10 14Z", "#FFBE3F", "#FF6926");
                Face("M10 9H38V13H10Z M19 22H29L26 27H22Z", "#C64911");
                break;
        }
        art.Freeze();
        return new Image { Source = new DrawingImage(art), Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center };
    }
}
