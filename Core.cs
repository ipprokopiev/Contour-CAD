using Microsoft.Win32;

partial class Studio : Window
{
    internal int selected = -1, active = -1;
    internal Board board;
    internal bool en, dark, model;
    bool busy;
    internal Action apply;
    internal Body[] bodies = [];
    string name = "", operation = "Start", command = "";
    readonly Stack<Frame> past = new(), future = new();
    readonly HashSet<int> hidden = new(), edges = new();
    internal readonly Kernel kernel = new();
    Frame saved;
    Frame Current => new(doc, bodies, operation, active, design);
    internal Frame[] Frames() => past.Reverse().Append(Current).ToArray();
    bool Dirty => doc != saved.Sketch || bodies != saved.Bodies || saved.Plan != null && saved.Plan != design;
    string L(string bg, string eng) => en ? eng : bg;
    string Kind(ShapeType t) => t switch
    {
        ShapeType.Circle => L("Окръжност", "Circle"),
        ShapeType.Rectangle => L("Правоъгълник", "Rectangle"),
        _ => L("Линия", "Line")
    };
    public Studio()
    {
        Width = Math.Min(1440, SystemParameters.WorkArea.Width); Height = Math.Min(900, SystemParameters.WorkArea.Height);
        MinWidth = 980; MinHeight = 590; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontSize = 13; FontFamily = new FontFamily("Segoe UI"); UseLayoutRounding = true;
        board = new(this); saved = Current;
        Layout();
        Closing += (_, e) => e.Cancel = busy || !Discard();
        Closed += (_, _) => { EndPull(); kernel.Dispose(); };
        PreviewKeyDown += (_, e) => { if (!busy) Guard(() => KeyPress(e)); };
        Refresh();
    }
    void Caption() => Title = "Contour CAD   0.9.3     /     " + (name == "" ? L("Без име", "Untitled") : name) + (Dirty ? "   *" : "");
    internal Exception testFailure;
    internal bool testing;
    internal bool Busy => busy;
    void Error(Exception ex)
    {
        if (testing) { testFailure = ex; return; }
        var message = ex.Message switch
        {
            "diameter" => L("Избраният размер не съответства на диаметъра.", "The selected size does not match the diameter."),
            "cylinder" => L("Изберете цяла цилиндрична стена.", "Select a full cylindrical face."),
            "pitch" => L("Проверете стъпката. Максимум 49 навивки.", "Check pitch. Maximum 49 turns."),
            "face" => L("Изберете подходяща стена в 3D изгледа.", "Select a suitable face in the viewport."),
            "path" => L("Започнете по нормалата и задайте точки във формат U V W, по една на ред.", "Start along the normal. Enter U V W points, one per line."),
            "profile" => L("Изберете затворен контур без пресичания и валидна дължина.", "Choose a closed, simple profile and a valid distance."),
            "miss" => L("Телата не се пресичат или отворът е извън детайла.", "Bodies do not meet or the hole misses the part."),
            "empty" => L("Няма оставащо твърдо тяло.", "No solid remains."),
            "edge" => L("Посочете ръб и положителен размер.", "Select an edge and a positive size."),
            "limit" => L("Надвишен размер на файла или модела.", "File or model exceeds limits."),
            _ => L("Проверете избора, размерите и файла. ", "Check selection, dimensions and file. ") + ex.Message
        };
        MessageBox.Show(this, message, "Contour CAD", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    void Guard(Action a) { try { a(); } catch (Exception e) { Error(e); } }
    async void Work<T>(Func<T> compute, Action<T> finish)
    {
        if (busy) return;
        busy = true; layout.IsEnabled = false; Mouse.OverrideCursor = Cursors.Wait;
        status.Text = L("Изчисляване…", "Computing…");
        try { var result = await Task.Run(compute); finish(result); }
        catch (Exception e) { Error(e); }
        finally { layout.IsEnabled = true; busy = false; Mouse.OverrideCursor = null; status.Text = Hint(); }
    }
    public void Warn() => MessageBox.Show(this, L("Проверете размерите и зависимостите. Минимум 0,01 mm.", "Check dimensions and constraints. Minimum 0.01 mm."), "Contour");
    bool Discard() => !Dirty || MessageBox.Show(this, L("Отхвърляне на незаписаните промени?", "Discard unsaved changes?"), "Contour", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
    internal void LoadDoc(Sketch sketch, string title = "") => LoadFrames([new(sketch, [], "Start", -1)], title);
    internal void LoadFrames(Frame[] history, string title)
    {
        name = title; past.Clear(); future.Clear();
        foreach (var f in history.SkipLast(1)) past.Push(f);
        saved = history.Last(); Restore(saved); saved = Current; board.Fit();
    }
    void Open()
    {
        var f = new OpenFileDialog { Filter = "Contour CAD / STEP|*.contour9;*.contour8;*.contour7;*.contour6;*.contour5;*.contour4;*.contour3;*.contour2;*.contour0;*.step;*.stp;*.stl;*.obj;*.3mf|Mesh · mm|*.stl;*.obj;*.3mf" };
        if (f.ShowDialog(this) != true) return;
        string path = f.FileName;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".stl" or ".obj" or ".3mf") { OpenPrint(path); return; }
        if (ext is ".step" or ".stp") { Import(path); return; }
        if (!Discard()) return;
        if (ext is ".contour9" or ".contour8" or ".contour7" or ".contour6" or ".contour5" or ".contour4" or ".contour3") Work(() => Project.Read(path, kernel), frames => LoadFrames(frames, Path.GetFileName(path)));
        else LoadDoc(Sketch.Read(path), Path.GetFileName(path));
    }
    void Import(string path = null)
    {
        if (path == null)
        {
            var f = new OpenFileDialog { Filter = "STEP|*.step;*.stp" };
            if (f.ShowDialog(this) != true) return; path = f.FileName;
        }
        Work(() => kernel.Import(path), items => ChangeBodies("Import", items));
    }
    void Save()
    {
        var f = new SaveFileDialog { Filter = "Contour CAD 0.9.3|*.contour9", FileName = Path.GetFileNameWithoutExtension(name) };
        if (f.ShowDialog(this) == true)
        {
            Project.Save(f.FileName, past.Reverse().Append(Current));
            saved = Current; name = Path.GetFileName(f.FileName); Refresh();
        }
    }
    void Export(bool step)
    {
        var f = new SaveFileDialog { Filter = step ? "STEP|*.step" : "STL (mm)|*.stl" };
        if (f.ShowDialog(this) != true) return;
        var path = f.FileName;
        var visible = bodies.Where((_, i) => !hidden.Contains(i)).ToArray();
        if (step && visible.Length == 0) throw new InvalidDataException("empty");
        Work(() => { if (step) kernel.Step(path, visible); else bodies[active].STL(path); return true; }, _ => { });
    }
    public void Commit(Sketch next, int i)
    {
        next.Check();
        if (next != doc)
        {
            if (doc.Items.Length == next.Items.Length && design.Steps.Any(f => f.Sketch?.Id == doc.Id))
            {
                var steps = design.Steps.Select(f => f.Sketch?.Id != doc.Id ? f : f with { Sketch = next }).ToArray();
                Regenerate(design with { Steps = steps }, next with { Profile = i }, true, "Edit"); return;
            }
            if (next.Items.Length < doc.Items.Length && design.Steps.Any(f => f.Sketch?.Id == doc.Id && selected < f.Sketch.Items.Length))
                throw new InvalidDataException(L("Профилът се използва. Върнете се преди операцията.", "Profile in use. Roll back before the operation."));
            past.Push(Current); future.Clear();
            operation = next.Items.Length > doc.Items.Length ? "Sketch" : next.Items.Length < doc.Items.Length ? "Delete" : "Edit";
            doc = next;
        }
        selected = i; Refresh();
    }
    internal void ChangeBodies(string op, Body[] result, int[] remove = null, Sketch sketch = null)
    {
        var next = bodies.Where((_, i) => remove == null || !remove.Contains(i)).ToArray();
        if (next.Length + result.Length > 100) throw new InvalidDataException("limit");
        past.Push(Current); future.Clear(); operation = op; doc = sketch ?? doc;
        bodies = [.. next, .. result];
        if (op == "Import" && remove == null)
        {
            var n = design.Steps.Length;
            var seed = new Feature("Import", [], [], [], [], Fixed: result.Select(x => x.Data).ToArray());
            design = design with { Steps = [.. design.Steps, seed], Keys = [.. design.Keys, .. result.Select((_, i) => n + "." + i)] };
        }
        else design = Design.From(bodies, design.Variables);
        active = result.Length == 0 ? bodies.Length - 1 : next.Length;
        extras = false; picked = -1; hidden.Clear(); edges.Clear(); command = "";
        if (bodies.Length > 0) ShowScene(op is not ("Fillet" or "Chamfer" or "Hole" or "Shell" or "Thread")); else ShowSketch();
    }
    void Restore(Frame f)
    {
        design = f.Plan ?? Design.From(f.Bodies, []);
        doc = f.Sketch; bodies = f.Bodies; operation = f.Op; active = f.Active; selected = doc.Profile;
        extras = false; picked = -1; hidden.Clear(); edges.Clear(); command = "";
        if (bodies.Length > 0 && operation is not ("Sketch" or "Edit" or "Delete" or "FaceSketch")) ShowScene(true); else ShowSketch();
    }
    internal void History(bool forward)
    {
        var from = forward ? future : past;
        if (!from.TryPop(out var next)) return;
        (forward ? past : future).Push(Current); Restore(next);
    }
    void Jump(int n)
    {
        var f = Current;
        while (past.Count > n) { future.Push(f); f = past.Pop(); }
        while (past.Count < n) { past.Push(f); f = future.Pop(); }
        Restore(f);
    }
    void ShowSketch()
    {
        bool fit = model;
        extras = false; picked = -1; board.Reset(); command = ""; model = false; stage.Children.Clear(); stage.Children.Add(board);
        if (fit) board.Fit();
        Refresh(); board.Focus();
    }
    internal void ShowModel()
    {
        if (selected < 0) { if (bodies.Length > 0) ShowScene(true); return; }
        Command("Extrude");
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--test")) return Tests.Run();
        var app = new Application();
        var studio = new Studio();
        if (args.Contains("--demo-pull")) studio.Loaded += (_, _) => studio.OpenExample("PullPlates");
        if (args.Contains("--demo-sheet")) studio.Loaded += (_, _) => studio.OpenExample("Enclosure");
        return app.Run(studio);
    }
}
