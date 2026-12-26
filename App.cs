using Microsoft.Win32;

partial class Studio : Window
{
    internal Sketch doc = Sketch.Empty;

    public void UpdateItem(Entity e)
    {
        try
        {
            if (e == null || !e.Valid()) throw new InvalidDataException();
            var next = doc.Edit(selected, e);
            Commit(Constraints.Solve(next, new Parameters(design.Variables)), selected);
        }
        catch (Exception ex) { Error(ex); }
    }
    public void SetTool(ShapeType? type)
    {
        if (model) return;
        extras = false; command = ""; board.Reset(type); if (type != null) selected = -1;
        Refresh(); board.Focus();
    }
    public void SelectItem(int i)
    {
        if (model) ShowSketch();
        extras = false; command = ""; board.Reset(); selected = i; Refresh(); board.Focus();
    }
    void Delete()
    {
        if (!model && selected >= 0) { board.Reset(); Commit(doc.Remove(selected), -1); }
    }

    void StartDimension()
    {
        if(selected>=0 && board.Tool==null) { Dimension(selected,false);return; }
        SetTool(null); board.DimensionMode=true; board.Cursor=Cursors.Cross; Refresh();
    }
    void KeyPress(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true } or ComboBoxItem) return;
        bool editing = Keyboard.FocusedElement is TextBox;
        if(Only2D && !editing && board.InputKey(e.Key)){ e.Handled=true;return; }
        if (e.Key == Key.S && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { e.Handled = true; SaveAs(); return; }
        if (e.Key == Key.P && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; ParametersDialog(); return; }
        if (Keyboard.FocusedElement is TextBox { AcceptsReturn: true } && e.Key == Key.Enter) return;
        if (!editing && e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.None) { Search(); e.Handled = true; return; }
        if (command == "Extrude" && e.Key == Key.Enter) { apply?.Invoke(); e.Handled = true; return; }
        if (command == "Extrude" && !editing && e.Key == Key.F) { pull?.Fit(); e.Handled = true; return; }
        if (editing && e.Key == Key.Enter) { apply?.Invoke(); e.Handled = true; return; }
        if (e.Key == Key.Escape) { if (command != "") { command = ""; Refresh(); } else if (model) ShowSketch(); else SetTool(null); e.Handled = true; return; }
        if (editing) return;
        if (model && e.Key == Key.I && Keyboard.Modifiers == ModifierKeys.None) { measure = !measure; calculateFit = true; Orbit(); Refresh(); e.Handled = true; return; }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.S: Save(); break;
                case Key.O: Open(); break;
                case Key.N: Welcome(false); break;
                case Key.Z: History(false); break;
                case Key.Y: History(true); break;
                default: return;
            }
        }
        else if (model && e.Key == Key.F) View(-.785, .615);
        else if (!model && Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.L: SetTool(ShapeType.Line); break;
                case Key.R: SetTool(ShapeType.Rectangle); break;
                case Key.C: SetTool(ShapeType.Circle); break;
                case Key.Delete: Delete(); break;
                case Key.F: board.Fit(); break;
                case Key.D: if(Only2D) StartDimension(); else if (selected >= 0) Dimension(selected, false); break;
                case Key.E: if (!Only2D && doc.Items.Length>0) Command("Extrude"); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }


    void SketchTools()
    {
        Label(properties, L("Работна равнина", "Sketch plane"), true);
        if (doc.Base != null) Label(properties, L("Стена   ·   U / V   ·   W навън", "Face   ·   U / V   ·   W outward"), true);
        var planes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(7, 0, 0, 0) };
        properties.Children.Add(planes);
        foreach (var plane in Enum.GetValues<Plane>())
            Btn(planes, " " + plane + " ", () => { board.Reset(); Commit(doc with { Plane = plane, Base = null }, selected); }, doc.Base == null && plane == doc.Plane);
        if (selected >= 0) EditFields();
        else
        {
            Label(properties, board.Tool == null ? L("Начало", "Getting started") : Kind(board.Tool.Value), true);
            Label(properties, board.Tool switch
            {
                ShapeType.Line => L("Посочете началната точка и следващите върхове. Затворете с клик върху началото. Shift задава хоризонтална или вертикална линия.", "Click the start and subsequent vertices. Click the start to close. Shift locks horizontal or vertical."),
                ShapeType.Rectangle => L("Посочете два срещуположни ъгъла. Задръжте Shift при втория клик за квадрат.", "Click opposite corners. Hold Shift on the second click for a square."),
                ShapeType.Circle => L("Посочете център и точка от окръжността.", "Click the center and a point on the circumference."),
                _ => L("Изберете инструмент от лентата или щракнете върху контур, за да редактирате размерите му.", "Pick a tool above or click an outline to edit its dimensions.")
            });
            if(Only2D) Label(properties,L("L   Линия · дължина и ъгъл\nR   Правоъгълник · ширина и височина\nC   Окръжност · диаметър\nD   Размер     F   Побери\n\nПосочете началото, въведете размер, сменете полето с Tab и потвърдете с Enter.","L   Line · length and angle\nR   Rectangle · width and height\nC   Circle · diameter\nD   Dimension     F   Fit\n\nPick a start, type a value, use Tab to switch fields and Enter to finish."));
            else Label(properties, L("L   Линия\nR   Правоъгълник\nC   Окръжност\nE   Изтегляне\nF   Побери всичко", "L   Line\nR   Rectangle\nC   Circle\nE   Extrude\nF   Fit all"));
            Label(properties, L("Колело за мащабиране. Задръжте средния бутон за преместване. Alt изключва прихващането временно.", "Scroll to zoom. Hold the middle button to pan. Alt temporarily disables snapping."));
        }

    }
}
