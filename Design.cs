record Feature(string Op, string[] Args, int[] Options, string[] Inputs, string[] Remove, Sketch Sketch = null, string[] Fixed = null, string Guard = "", bool Suppressed = false, MetalSpec Metal = null, int[] Regions = null);
record Variant(string Name, Variable[] Variables);
record Design(Variable[] Variables, Feature[] Steps, string[] Keys)
{
    public PrintJob Print { get; init; }
    public CamJob Cam { get; init; }
    public SheetSettings Sheet { get; init; }
    public SheetSettings AssemblySheet { get; init; }
    public Occurrence[] Parts { get; init; } = [];
    public Variant[] Variants { get; init; } = [];
    public static Design Empty => new([], [], []);
    public static Design From(Body[] bodies, Variable[] vars) => bodies.Length == 0 ? new(vars, [], []) : new(vars,
        [new("Import", [], [], [], [], Fixed: bodies.Select(x => x.Data).ToArray())], Enumerable.Range(0, bodies.Length).Select(i => "0." + i).ToArray());
}
record Built(Design Design, Sketch Sketch, Body[] Bodies, int Active);
partial class Studio
{
    internal Design design = Design.Empty;
    static string[] Names(Feature f) => f.Op switch
    {
        "Hole" => ["U", "V", "Ø"],
        "Extrude" or "ExtrudeCut" or "ExtrudeJoin" or "ExtrudeIntersect" => ["H", "Offset"],
        "Fillet" => ["R"],
        "Chamfer" => ["D"],
        "Shell" => ["Wall"],
        "Thread" => ["Pitch"],
        "Mirror" => ["Offset"],
        "Revolve" => ["Offset", "Angle"],
        "Loft" => ["H"],
        "Rectangular" => ["N1", "Step1", "N2", "Step2"],
        "Circular" => ["X", "Y", "Z", "Count", "Angle"],
        "Sweep" => Enumerable.Range(0, f.Args.Length).Select(i => "UVW"[i % 3] + (i / 3 + 1).ToString()).ToArray(),
        _ => []
    };
    static string ArgUnit(string key) => key switch { "N1" or "N2" or "Count" => "1", "Angle" => "deg", _ => "mm" };
    static string Signature(Body b)
    {
        string FaceCode(FaceInfo f)
        {
            if (f.Kind != "plane") return f.Kind[0] + (f.Internal ? "-" : "+");
            return string.Join("", f.Normal.Select(v => Math.Abs(v) < .00001 ? "0" : v < 0 ? "-" : "+"));
        }
        return b.Edges.Length + "/" + string.Join(",", b.Faces.Select(FaceCode));
    }
    static Sketch Attach(Sketch s, Dictionary<string, Body> pool)
    {
        if (s.Base is not { Owner: not null } b) return s;
        if (!pool.TryGetValue(b.Owner, out var owner) || b.Face < 0 || b.Face >= owner.Faces.Length || owner.Faces[b.Face].Kind != "plane" || Signature(owner) != b.Topology)
            throw new InvalidDataException("face");
        var basis = Support.From(owner, b.Face);
        if (Vector3D.DotProduct(Vector3D.CrossProduct(b.U, b.V), Vector3D.CrossProduct(basis.U, basis.V)) < .99999)
            throw new InvalidDataException("face");
        return s with { Base = basis with { Owner = b.Owner, Face = b.Face, Topology = b.Topology } };
    }
    internal Built Build(Design plan, Sketch current, int start = 0, Body[] initial = null)
    {
        var env = new Parameters(plan.Variables);
        List<string> keys = start == 0 ? [] : [.. plan.Keys];
        var pool = new Dictionary<string, Body>();
        for (int i = 0; i < keys.Count; i++) pool.Add(keys[i], initial[i]);
        var steps = plan.Steps.ToArray();
        int at = -1;
        for (int n = start; n < steps.Length; n++)
        {
            var f = steps[n];
            if (f.Suppressed) continue;
            try
            {
                if (f.Inputs.Any(key => !keys.Contains(key))) throw new InvalidDataException("Липсва зависимост / Missing input");
                var refs = f.Inputs.Select(id => pool[id]).ToArray();
                if (f.Guard != "" && Signature(refs[0]) != f.Guard) throw new InvalidDataException("Топология / Topology");
                if (f.Sketch != null)
                {
                    var sk = Constraints.Solve(Attach(f.Sketch, pool), env);
                    f = steps[n] = f with { Sketch = sk };
                }
                var result = Generate(f, refs, env);
                foreach (var k in f.Remove) if (!keys.Remove(k)) throw new InvalidDataException("Input");
                at = keys.Count;
                for (int j = 0; j < result.Length; j++) { string key = n + "." + j; keys.Add(key); pool.Add(key, result[j]); }
                if (keys.Count > 100) throw new InvalidDataException("limit");
            }
            catch (Exception ex) { throw new InvalidDataException($"#{n + 1} {f.Op}   ·   " + ex.Message, ex); }
        }
        // A newly appended feature may depend on a consumed support that was
        // evaluated when its source sketch was first created.
        var next = Constraints.Solve(start == 0 ? Attach(current, pool) : current, env);
        return new(plan with { Steps = steps, Keys = keys.ToArray(), Parts = AssemblyModel.Reconcile(plan.Parts, keys, steps) }, next, keys.Select(k => pool[k]).ToArray(), Math.Min(at, keys.Count - 1));
    }
    Body[] Generate(Feature f, Body[] input, Parameters env)
    {
        string op = f.Op; var o = f.Options;
        var names = Names(f); if (f.Args.Length != names.Length) throw new InvalidDataException("Arguments");
        var d = f.Args.Select((text, i) => env.Value(text, ArgUnit(names[i]))).ToArray();
        if (d.Any(v => Math.Abs(v) > 1000000)) throw new InvalidDataException("limit");
        int CountAt(int i) { if (d[i] < 1 || d[i] > 100 || d[i] != Math.Truncate(d[i])) throw new InvalidDataException("count"); return (int)d[i]; }
        var s = f.Sketch; var data = input.Select(b => b.Data).ToArray();
        Body[] Send(object request) => kernel.Run(request).Bodies;
        switch (op)
        {
            case "SheetMetal": case "FrameMetal": return Send(new { op, spec = f.Metal });
            case "Import": return Send(new { op = "Load", data = f.Fixed });
            case "Remove": return [];
            case "Extrude":
            case "ExtrudeJoin":
            case "ExtrudeCut":
            case "ExtrudeIntersect":
                // The plane override belongs to this feature, not to other uses of the same sketch.
                if (o.Length > 1)
                {
                    if (s.Base != null || !Enum.IsDefined((Plane)o[1])) throw new InvalidDataException("profile");
                    s = s with { Plane = (Plane)o[1] };
                }
                var extrusion = kernel.Extrude(s, o[0], d[0], d[1], f.Regions);
                return op == "Extrude" ? extrusion : kernel.PullBoolean(op[7..], input, extrusion.Single());
            case "Hole": return kernel.Hole(input[0], (Plane)o[0], d[0], d[1], d[2]);
            case "Fillet": case "Chamfer": return kernel.Modify(op, input[0], o, d[0]);
            case "Cut": case "Join": case "Intersect": return kernel.Combine(op, input[0], input[1]);
            case "Revolve":
                {
                    bool x = o[1] == 0;
                    var a = s.World(x ? new(0, d[0]) : new(d[0], 0), 0);
                    var b = s.World(x ? new(1, d[0]) : new(d[0], 1), 0);
                    var loop = s.Outline(o[0]); double Offset(Point p) => x ? p.Y : p.X;
                    if (loop.Length < 3 || loop.Min(Offset) < d[0] && loop.Max(Offset) > d[0]) throw new InvalidDataException("profile");
                    return Send(new { op, first = Section(s, o[0], 0), origin = XYZ(a), axis = Axis(b - a), angle = d[1] });
                }
            case "Loft":
                {
                    if (Math.Abs(d[0]) < .01) throw new InvalidDataException("profile");
                    var items = o.Skip(1).Select((id, i) => Section(s, id, (i + 1) * d[0] / (o.Length - 1))).ToArray();
                    return Send(new { op, first = Section(s, o[0], 0), sections = items });
                }
            case "Sweep":
                {
                    var r = Rect.Empty; foreach (var p in s.Outline(o[0])) r.Union(p);
                    var c = r.TopLeft + (r.BottomRight - r.TopLeft) / 2;
                    var path = new List<double[]> { XYZ(s.World(c, 0)) };
                    if (d.Length < 3 || d[0] != 0 || d[1] != 0 || d[2] == 0 || d.Length > 150) throw new InvalidDataException("path");
                    for (int i = 0; i < d.Length; i += 3) path.Add(XYZ(s.World(c + new Vector(d[i], d[i + 1]), d[i + 2])));
                    return Send(new { op, first = Section(s, o[0], 0), path });
                }
            case "Thread": return Send(new { op, data, face = o[0], pitch = d[0], left = o[1] == 1 });
            case "Shell": return Send(new { op, data, face = o[0], size = d[0] });
            case "Mirror": return Send(new { op, data, axis = Unit(o[0]), origin = Unit(o[0]).Select(v => v * d[0]) });
            case "Rectangular":
                if (d[0] > 1 && d[1] == 0 || d[2] > 1 && d[3] == 0) throw new InvalidDataException("step");
                return Send(new { op, data, counts = new[] { CountAt(0), CountAt(2) }, u = Unit(o[0]).Select(v => v * d[1]), v = Unit(o[1]).Select(v => v * d[3]) });
            case "Circular": return Send(new { op, data, axis = Unit(o[0]), origin = d[..3], count = CountAt(3), angle = d[4] });
            default: throw new InvalidDataException(op);
        }
    }
    internal void Record(string op, string[] args, int[] options, int[] input, int[] remove, Sketch source = null, int[] regions = null)
    {
        var plan = design;
        string Key(int i) => plan.Keys[i];
        var guard = op is "Shell" or "Thread" or "Fillet" or "Chamfer" ? Signature(bodies[input[0]]) : "";
        var f = new Feature(op, args, options, input.Select(Key).ToArray(), remove.Select(Key).ToArray(), source, Guard: guard, Regions: regions);
        var candidate = plan with { Steps = [.. plan.Steps, f] };
        int start = plan.Steps.Length;
        if (source?.Base?.Owner is string owner && !plan.Keys.Contains(owner)) start = 0;
        Work(() => Build(candidate, source ?? doc, start, bodies), built => Publish(built, op));
    }
    void Publish(Built b, string op, bool editSketch = false)
    {
        past.Push(Current); future.Clear();
        design = b.Design; doc = b.Sketch; bodies = b.Bodies; operation = op; active = b.Active;
        selected = doc.Profile; extras = false; picked = -1; hidden.Clear(); edges.Clear(); command = "";
        if (editSketch || bodies.Length == 0) { ShowSketch(); board.InvalidateVisual(); }
        else ShowScene(true);
    }
    internal void Suppress(int index)
    {
        var steps = design.Steps.ToArray(); var f = steps[index]; steps[index] = f with { Suppressed = !f.Suppressed };
        Regenerate(design with { Steps = steps }, doc, false, "Suppress");
    }
    internal void MoveStep(int index, int offset)
    {
        int next = index + offset;
        var steps = design.Steps.ToArray();
        if (next < 0 || next >= steps.Length) return;
        (steps[index], steps[next]) = (steps[next], steps[index]);
        string Swap(string key)
        {
            int sep = key.IndexOf('.'); int slot = int.Parse(key[..sep]);
            return (slot == index ? next : slot == next ? index : slot) + key[sep..];
        }
        Sketch Remap(Sketch s) => s?.Base?.Owner == null ? s : s with { Base = s.Base with { Owner = Swap(s.Base.Owner) } };
        for (int j = 0; j < steps.Length; j++) steps[j] = steps[j] with
        {
            Inputs = steps[j].Inputs.Select(Swap).ToArray(),
            Remove = steps[j].Remove.Select(Swap).ToArray(),
            Sketch = Remap(steps[j].Sketch)
        };
        Regenerate(design with { Steps = steps, Print = design.Print == null ? null : design.Print with { Items = design.Print.Items.Select(p => p.Local == null && design.Keys.Contains(p.Key) ? p with { Key = Swap(p.Key) } : p).ToArray() }, Cam = design.Cam is { Source.Length: > 0 } job && design.Keys.Contains(job.Source) ? job with { Source = Swap(job.Source) } : design.Cam, Parts = design.Parts.Select(p => p with { Key = Swap(p.Key) }).ToArray() }, Remap(doc), false, "Reorder");
    }
    internal void Regenerate(Design next, Sketch sketch, bool stay = false, string op = "Parameters")
    {
        var env = new Parameters(next.Variables);
        if (next.Steps.Length == 0) { Publish(new(next, Constraints.Solve(sketch, env), [], -1), op, true); return; }
        Work(() => Build(next, sketch), result => Publish(result with { Active = result.Bodies.Length == 0 ? -1 : Math.Clamp(active, 0, result.Bodies.Length - 1) }, op, stay));
    }
}
