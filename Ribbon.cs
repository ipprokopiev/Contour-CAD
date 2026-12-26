using System.Windows.Shapes;
partial class Studio
{
    static readonly Dictionary<string, string> paths = new()
    {
        ["Print"] = "M3,20 L12,16 22,20 12,24 Z M6,2 H18 V8 L15,11 H9 L6,8 Z M10,11 V14 H14 V11 M12,14 V17 M6,6 H18",
        ["CAM"] = "M8,1 H16 V11 L14,14 H10 L8,11 Z M10,14 V19 H14 V14 M2,15 H7 V20 H17 V15 H22 V23 H2 Z M8,6 H16",
        ["Polygon"] = "M6,3 L18,3 23,12 18,21 6,21 1,12 Z M10,12 H14 M12,10 V14",
        ["Slot"] = "M6,7 H18 A5,5 0 1 1 18,17 H6 A5,5 0 1 1 6,7 Z M6,10 V14 M4,12 H8 M18,10 V14 M16,12 H20",
        ["SheetMetal"] = "M2,6 L9,2 9,11 16,15 16,6 23,2 23,14 16,19 9,15 2,19 Z M2,6 L2,19 M16,15 L23,11 M9,11 L2,15",
        ["FrameMetal"] = "M2,7 L12,2 22,7 12,12 Z M6,7 L12,4 18,7 12,10 Z M2,7 V18 L4,19 V10 M22,7 V18 L20,19 V10 M11,12 V22 H13 V12 M12,4 V8",
        ["Sketch"] = "M3,7 L19,7 19,22 3,22 Z M8,18 L9,14 21,2 24,5 12,17 Z M18,5 L21,8",
        ["Extrude"] = "M2,9 L11,5 21,9 12,14 Z M2,9 L2,18 12,23 21,18 21,9 M12,14 L12,23 M12,10 L12,1 M8,5 L12,1 16,5",
        ["Body"] = "M2,7 L12,2 22,7 12,12 Z M2,7 L2,17 12,23 22,17 22,7 M12,12 L12,23",
        ["Hole"] = "M2,8 L12,3 22,8 22,17 12,22 2,17 Z M2,8 L12,14 22,8 M12,14 L12,22 M8,8 A4,2 0 1 1 16,8 A4,2 0 1 1 8,8 Z",
        ["Fillet"] = "M3,22 L3,12 Q3,3 12,3 L22,3 22,22 Z M3,12 L10,12 Q10,5 16,3 M10,12 L10,22",
        ["Chamfer"] = "M3,22 L3,11 11,3 22,3 22,22 Z M3,11 L12,11 20,3 M12,11 L12,22",
        ["Join"] = "M2,3 H15 V10 H22 V22 H10 V15 H2 Z M8,9 H16 M12,5 V13",
        ["Cut"] = "M2,3 H15 V8 H9 V16 H16 V22 H2 Z M12,5 H22 V13 H12 Z",
        ["Intersect"] = "M2,2 H15 V15 H2 Z M9,9 H22 V22 H9 Z M9,12 L12,9 M12,15 L15,12",
        ["Line"] = "M3,18 L18,3 M1,18 H6 V23 H1 Z M18,1 H23 V6 H18 Z",
        ["Rectangle"] = "M2,5 H22 V20 H2 Z M2,5 L22,20",
        ["Circle"] = "M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M8,12 H16 M12,8 V16",
        ["Select"] = "M4,2 L21,13 14,14 18,21 14,23 10,16 5,21 Z",
        ["Fit"] = "M2,9 V2 H9 M15,2 H22 V9 M22,15 V22 H15 M9,22 H2 V15 M7,7 H17 V17 H7 Z",
        ["Snap"] = "M2,6 H22 M2,12 H22 M2,18 H22 M6,2 V22 M12,2 V22 M18,2 V22",
        ["Dim"] = "M2,4 V21 M22,4 V21 M2,12 H22 M6,8 L2,12 6,16 M18,8 L22,12 18,16",
        ["Import"] = "M3,13 V21 H21 V13 M12,1 V16 M6,10 L12,16 18,10",
        ["Export"] = "M3,13 V21 H21 V13 M12,17 V2 M6,8 L12,2 18,8",
        ["Delete"] = "M5,7 H19 L18,22 H6 Z M2,4 H22 M9,3 V1 H15 V3 M10,10 V18 M14,10 V18",
        ["Revolve"] = "M7,4 Q20,1 21,12 Q20,23 7,20 A5,8 0 0 1 7,4 Z M7,4 A5,8 0 0 1 7,20 M2,12 H23 M16,2 L20,1 20,5",
        ["Sweep"] = "M2,18 L2,12 Q2,3 11,3 H22 V10 H12 Q9,10 9,13 V18 Z M2,18 A3.5,2 0 1 0 9,18 A3.5,2 0 1 0 2,18 M19,3 Q16,6 19,10",
        ["Loft"] = "M2,18 L7,5 A5,2 0 0 1 17,5 L22,18 13,23 Z M7,5 A5,2 0 0 0 17,5 L13,23",
        ["Shell"] = "M2,6 L12,1 22,6 22,17 12,23 2,17 Z M2,6 L12,11 22,6 M12,11 V23 M6,6 L12,3 18,6 12,9 Z M12,3 V9",
        ["Mirror"] = "M2,5 L9,9 9,20 2,16 Z M22,5 L15,9 15,20 22,16 Z M12,1 V23",
        ["Circular"] = "M12,4 A8,8 0 1 0 20,12 M9,1 H15 V7 H9 Z M17,9 H23 V15 H17 Z M9,17 H15 V23 H9 Z M1,9 H7 V15 H1 Z",
        ["Rectangular"] = "M2,3 H10 V11 H2 Z M14,3 H22 V11 H14 Z M2,14 H10 V22 H2 Z M14,14 H22 V22 H14 Z",
        ["FaceSketch"] = "M2,6 L12,1 22,6 12,12 Z M2,6 L2,17 12,23 22,17 22,6 M12,12 V23 M4,12 L10,15 10,20 4,17 Z",
        ["Thread"] = "M4,5 A8,3 0 1 1 20,5 V19 A8,3 0 0 1 4,19 Z M4,5 Q11,11 20,5 M4,9 Q11,15 20,9 M4,13 Q11,19 20,13 M4,17 Q11,23 20,17",
        ["Grid"] = "M1,12 L12,5 23,12 12,19 Z M4,10 L15,17 M8,7 L19,14 M4,14 L15,7 M8,17 L19,10",
        ["Constraints"] = "M2,17 L13,6 M8,21 L19,10 M1,6 H7 M4,3 V9 M17,16 H23 V22 H17 Z",
        ["Start"] = "M3,12 L12,3 21,12 V22 H3 Z"
    };
    internal UIElement ToolIcon(string id, double size = 24)
    {
        if (id == "Parameters") return new TextBlock { Text = "ƒx", FontFamily = new FontFamily("Cambria"), FontStyle = FontStyles.Italic, FontWeight = FontWeights.Bold, Foreground = B(dark ? "#6FCCFF" : "#0078B7"), FontSize = size, Width = size + 3 };
        string key = id switch { "Edit" => "Sketch", "Remove" => "Delete", _ => id };
        if (size >= 22 && paths.ContainsKey(key) && key is not ("Constraints" or "Select" or "Line" or "Dim" or "Snap" or "Rectangle" or "Fit" or "Circle" or "Import" or "Export" or "Grid"))
        {
            var draw = new DrawingGroup();
            var outline = Geometry.Parse(paths[key]);
            var fill = new LinearGradientBrush(Color.FromRgb(192, 237, 255), Color.FromRgb(51, 135, 243), 66);
            var border = new Pen(B(dark ? "#9CD4FF" : "#145798"), 1.05) { LineJoin = PenLineJoin.Round };
            draw.Children.Add(new GeometryDrawing(fill, border, outline));
            void Overlay(string data, string color) => draw.Children.Add(new GeometryDrawing(B(color), new Pen(B(dark ? "#D5EFFF" : "#134F9A"), .8), Geometry.Parse(data)));
            switch (key)
            {
                case "Shell": Overlay("M6,6 L12,3 18,6 12,9 Z", "#395775"); break;
                case "FaceSketch": Overlay("M3,8 L11,12 11,21 3,17 Z", "#FFBB4E"); break;
                case "Hole": Overlay("M8,8 A4,2 0 1 1 16,8 A4,2 0 1 1 8,8 Z", "#233E5D"); break;
                case "Extrude": Overlay("M10,11 V6 H7 L12,0 17,6 H14 V11 Z", "#40A4E8"); break;
                case "Cut": Overlay("M12,5 H22 V13 H12 Z", "#EA8257"); break;
                case "Intersect": Overlay("M9,9 H15 V15 H9 Z", "#FFC75E"); break;
                case "Sketch": Overlay("M8,18 L9,14 21,2 24,5 12,17 Z", "#FFC653"); break;
                case "Chamfer": Overlay("M3,11 L11,3 20,3 12,11 Z", "#78CAEE"); break;
                case "Fillet": Overlay("M3,12 Q3,3 12,3 L16,3 Q10,5 10,12 Z", "#78CAEE"); break;
                case "Mirror": Overlay("M22,5 L15,9 15,20 22,16 Z", "#9FE1CE"); break;
            }
            return new Image { Source = new DrawingImage(draw), Width = size, Height = size, Margin = new Thickness(1, 2, 1, 2) };
        }
        var c = B(key is "Delete" or "Cut" ? "#E36C3D" : key is "Hole" or "Fillet" or "Chamfer" ? "#1AA58F" : dark ? "#7AC6FF" : "#1169D8");
        return new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(paths.GetValueOrDefault(key, paths["Body"])),
            Stretch = Stretch.Uniform,
            Stroke = c,
            StrokeThickness = 1.65,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = key is "Line" or "Snap" or "Dim" or "Fit" or "Import" or "Export" ? null : B(dark ? "#264875" : "#DBECFF"),
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(1, 2, 1, 2)
        };
    }
}
