using System.Windows.Threading;

partial class Studio
{
    internal Pull pull;
    void EndPull()
    {
        if (pull == null) return;
        var old = pull; pull = null;
        old.Stop();
        if (stage.Children.Contains(old.Host))
        {
            stage.Children.Remove(old.Host);
            if (!model && !stage.Children.Contains(board)) stage.Children.Add(board);
        }
    }
    void StartPull()
    {
        double[][][][] cells=null;
        if(doc.Items.Length>1)
        {
            try { cells=kernel.Regions(doc).Regions; }
            catch(Exception) { Label(properties,L("Неуспешно разделяне на областите.","Could not split sketch regions.")); }
        }
        if (doc.Outline(selected).Length < 3 && !(cells?.Length>0))
        {
            Label(properties, L("Изберете затворен контур. При линии свържете краищата.", "Choose a closed profile. Connect the line endpoints."));
            Btn(properties, L("Към скицата", "Back to sketch"), ShowSketch); return;
        }
        pull = new Pull(this,cells);
        stage.Children.Clear(); stage.Children.Add(pull.Host);
        apply = pull.Apply;
        pull.Change();
    }

    internal sealed partial class Pull
    {
        readonly Studio ui;
        readonly Sketch original;
        readonly Body[] solids;
        readonly int profile;
        Point[] loop;
        Point center;
        internal readonly TextBox height, offset;
        internal readonly ComboBox plane;
        internal readonly StackPanel targets = new();
        readonly Button confirm;
        readonly TextBlock report, description;
        readonly Dictionary<string, Button> modes = new();
        readonly HashSet<int> excluded = [];
        readonly Kernel preview = new();
        readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(115) };
        bool stopped, working;
        int revision;
        internal bool Ready { get; private set; }
        internal int[] Hits { get; private set; }
        internal string Mode { get; private set; } = "Extrude";
        internal Body[] Result { get; private set; } = [];
        Body tool;
        Sketch lastSketch;
        double lastHeight, lastStart;
        double distance, start;
        string T(string bg, string en) => ui.L(bg, en);
        Sketch Current => original.Base == null ? original with { Plane = (Plane)plane.SelectedIndex } : original;
        string Caption(string mode) => mode == "Extrude" ? T("Ново тяло", "New body") : ui.Tr(mode);
        internal Pull(Studio studio,double[][][][] cells=null)
        {
            ui = studio; original = ui.doc; solids = ui.bodies; profile = Math.Clamp(ui.selected,0,original.Items.Length-1);
            loop = original.Outline(profile);
            if(cells?.Length>0 && (cells.Length>1 || loop.Length<3))
            {
                regions=cells;
                loop=RegionPoints(0);
                pickButton=ui.Btn(ui.properties,T("Избери области","Select profiles"),()=>SelectRegions([]));
            }
            var r = Rect.Empty; foreach (var p in loop) r.Union(p);
            center = new(r.X + r.Width / 2, r.Y + r.Height / 2);
            Hits = new int[solids.Length];
            if (original.Base == null)
                plane = ui.Combo(T("Равнина и посока", "Plane and direction"), ["XY     /    +Z", "XZ     /    −Y", "YZ     /    +X"], (int)original.Plane);
            else ui.Label(ui.properties, T("Стена   /   W навън", "Face   /   W outward"));
            height = ui.Field(T("Дължина", "Distance"), regions==null ? original.Height : 0);
            offset = ui.Field(T("Начало", "Offset"), 0);
            ui.Btn(ui.properties, T("⇅   Обърни посоката", "⇅   Reverse direction"), () => height.Text = (-ui.Num(height)).ToString("R"));
            report = ui.Label(ui.properties, "", true);
            if (solids.Length > 0)
            {
                var choices = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(7, 4, 7, 0) };
                ui.properties.Children.Add(choices);
                foreach (var kind in new[] { "Extrude", "Join", "Cut", "Intersect" })
                {
                    var b = ui.Btn(choices, Caption(kind), () => Choose(kind)); b.Padding = new Thickness(2, 7, 2, 7); b.FontSize = 12;
                    modes.Add(kind, b);
                }
                ui.properties.Children.Add(targets);
            }
            description = ui.Label(ui.properties, "");
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 3, 0, 0) };
            ui.properties.Children.Add(actions);
            confirm = ui.Btn(actions, T("Приложи", "Apply"), Apply, true);
            ui.Btn(actions, T("Отказ", "Cancel"), ui.ShowSketch);
            ui.Label(ui.properties, original.Base == null ?
                T("Влачете X, Y или Z за избор на равнина. Влачете бялата стрелка за дължина.", "Drag X, Y or Z to choose a plane. Drag the white arrow for distance.") :
                T("Влачете стрелката през стената, за да обърнете посоката.", "Drag the arrow through the face to reverse direction."));
            InitView();
            InitDimension();
            if(regions!=null) pickButton.IsEnabled=false;
            timer.Tick += (_, _) => Inspect();
            height.TextChanged += (_, _) => Change();
            offset.TextChanged += (_, _) => Change();
            if (plane != null) plane.SelectionChanged += (_, _) => { Change(); if (!drag) Fit(); };
        }
        internal void Stop()
        {
            stopped = true; timer.Stop(); if (Host.IsMouseCaptured) Host.ReleaseMouseCapture();
            if (!working) preview.Dispose();
        }
        bool Included(int i) => !ui.hidden.Contains(i) && Hits[i] > 0 && (Mode == "Join" || Hits[i] == 2) && !excluded.Contains(i);
        internal int[] Selection() => Mode == "Extrude" ? [] : Enumerable.Range(0, solids.Length).Where(Included).ToArray();
        internal void Choose(string op)
        {
            Mode = op; Change();
        }
        void Style()
        {
            foreach (var (key, b) in modes)
            {
                b.Background = key == Mode ? B(Tint) : ui.Soft;
                b.Foreground = key == Mode ? Brushes.White : ui.Ink;
                b.IsEnabled = key == "Extrude" || Hits.Any(x => key == "Join" ? x > 0 : x == 2);
            }
        }
        string Tint => Mode switch { "Join" => "#138264", "Cut" => "#C44132", "Intersect" => "#7453B5", _ => "#0879BC" };
        bool applyWhenReady;
        internal void Change()
        {
            applyWhenReady=false;
            revision++; timer.Stop(); Ready = confirm.IsEnabled = false;
            Result = []; targets.Children.Clear();
            Style(); RestoreSolids();

            try
            {
                distance = ui.Num(height); start = ui.Num(offset);
                if (!double.IsFinite(distance) || !double.IsFinite(start) || (Math.Abs(distance)<.01 && !(regions!=null && distance==0)) || Math.Abs(distance)>10000 || Math.Abs(start) > 20000) throw new InvalidDataException();
            }
            catch
            {
                report.Text = T("Проверете размерите", "Check dimensions");
                description.Text = T("Дължина от 0,01 до 10 000 mm в двете посоки.", "Distance from 0.01 to 10,000 mm in either direction.");
                overlay.Children.Clear(); return;
            }
            if(regions!=null && selectedRegions.Length==0)
            {
                report.Text=T("Избери една или повече области","Select one or more profiles");
                description.Text=T("Щракни за добавяне · Ctrl + щракване за премахване","Click to add · Ctrl + click to remove");
                if(!fitted) Fit(); else Draw();
                return;
            }
            if(distance==0)
            {
                report.Text=T("Влачи стрелката или въведи размер","Drag the arrow or type a distance");
                description.Text=T("Щракни за добавяне · Ctrl + щракване за премахване","Click to add · Ctrl + click to remove");
                if(!fitted) Fit(); else Draw();
                return;
            }
            report.Text = T("Проверка…", "Checking…"); description.Text = "";
            if (!fitted) Fit(); else Draw();
            Ghost();
            timer.Start();
        }
        async void Inspect()
        {
            if (working || stopped) return;
            timer.Stop(); working = true;
            int id = revision; var sketch = Current; var h = distance; var z = start; var picked=selectedRegions;
            var visible = Enumerable.Range(0, solids.Length).Where(i => !ui.hidden.Contains(i)).ToArray();
            try
            {
                if (tool == null || lastSketch != sketch || lastHeight != h || lastStart != z)
                {
                    var (fresh, contacts) = await Task.Run(() =>
                    {
                        var b = preview.Extrude(sketch, profile, h, z,picked);
                        return (b, b.Length==1 ? preview.Contacts(b[0], visible.Select(i => solids[i]).ToArray()) : new int[visible.Length]);
                    });
                    if (stopped || id != revision) return;
                    lastSketch = sketch; lastHeight = h; lastStart = z;
                    if(fresh.Length>1)
                    {
                        tool=null; ghostMesh=null; Hits=new int[solids.Length]; Mode="Extrude"; Style();
                        Result=fresh; ShowResult([]); Ready=confirm.IsEnabled=true;
                        report.Text=T("Нови тела","New bodies")+" · "+fresh.Length;
                        description.Text=T("За булева операция изберете свързани области.","Select connected profiles for a Boolean operation."); Draw(); return;
                    }
                    tool = fresh[0];
                    ghostMesh = tool.Mesh();
                    Hits = new int[solids.Length];
                    for (int i = 0; i < visible.Length; i++) Hits[visible[i]] = contacts[i];
                }
                var body = tool;
                Style();
                int count = Hits.Count(x => x == 2), touches = Hits.Count(x => x == 1);
                report.Text = count > 0 ? T("Пресечени тела", "Overlapping bodies") + "   " + count :
                    touches > 0 ? T("Допир по стена", "Face contact") + "   " + touches :
                    T("Без пресичане", "No overlap");
                for (int i = 0; i < Hits.Length; i++)
                {
                    if (Hits[i] == 0) continue;
                    int at = i;
                    var check = new CheckBox
                    {
                        Content = ui.BodyName(i) + (Hits[i] == 1 ? T("  ·  допир", "  ·  contact") : ""),
                        Margin = new Thickness(12, 5, 4, 2),
                        Foreground = ui.Ink,
                        IsChecked = Included(i),
                        IsEnabled = Mode != "Extrude" && (Mode == "Join" || Hits[i] == 2)
                    };
                    targets.Children.Add(check);
                    check.Click += (_, _) => { if (check.IsChecked == true) excluded.Remove(at); else excluded.Add(at); Change(); };
                }
                var ids = Selection();
                if (Mode != "Extrude" && ids.Length == 0)
                {
                    description.Text = T("Изберете подходящо тяло или „Ново тяло“.", "Select an eligible target or New body."); Draw(); return;
                }
                var mode = Mode;
                if (mode != "Extrude")
                {
                    var result = await Task.Run(() => preview.PullBoolean(mode, ids.Select(i => solids[i]).ToArray(), body));
                    if (stopped || id != revision) return;
                    Result = result;
                }
                else Result = [body];
                description.Text = mode == "Extrude" && count + touches > 0 ?
                    T("Изберете операция или оставете отделно тяло.", "Choose an operation or keep a separate body.") :
                    Caption(mode) + "   ·   " + Result.Sum(b => b.Volume).ToString("0.##") + " mm³";
                ShowResult(ids);
                Ready = confirm.IsEnabled = true; Draw();
            }
            catch (Exception ex)
            {
                if (stopped || id != revision) return;
                Ready = confirm.IsEnabled = false;
                report.Text = T("Невъзможна операция", "Operation unavailable");
                description.Text = ex.Message == "empty" ? T("Не остава материал.", "No material remains.") : T("Проверете контура и целите.", "Check the profile and targets.");
            }
            finally { working = false; if (stopped) preview.Dispose(); else if(applyWhenReady && Ready && id==revision) Apply(); }
        }
        internal void Apply()
        {
            if (stopped || ui.busy || drag) return;
            if(!Ready){applyWhenReady=timer.IsEnabled || working;return;}
            applyWhenReady=false;
            int[] ids = Selection();
            int[] options = original.Base == null ? [profile, plane.SelectedIndex] : [profile];
            ui.Record(Mode == "Extrude" ? Mode : "Extrude" + Mode, [height.Text, offset.Text], options, ids, ids,
                original with { Height = Math.Abs(distance), Profile = profile }, regions==null ? null : selectedRegions);
        }
    }
}
