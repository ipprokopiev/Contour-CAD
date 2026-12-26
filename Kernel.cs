using System.Diagnostics;
using System.Text.Json;

record Body(string Data, double Volume, double[] XYZ, int[] Indices, double[][] Edges, FaceInfo[] Faces, double[] Bounds)
{
    public MeshGeometry3D Mesh() => DisplayGeometry.For(this).Surface(this);
    public void STL(string file)
    {
        var tmp = file + Guid.NewGuid() + ".tmp";
        using (var writer = new BinaryWriter(File.Create(tmp)))
        {
            writer.Write(new byte[80]); writer.Write(Indices.Length / 3);
            Point3D Vertex(int i)
            {
                int j = Indices[i] * 3;
                return new((float)XYZ[j], (float)XYZ[j + 1], (float)XYZ[j + 2]);
            }
            for (int i = 0; i < Indices.Length; i += 3)
            {
                var a = Vertex(i); var b = Vertex(i + 1); var c = Vertex(i + 2);
                var n = Vector3D.CrossProduct(b - a, c - a);
                if (n.Length == 0) throw new InvalidDataException();
                n.Normalize();
                foreach (var v in new[] { n, (Vector3D)a, (Vector3D)b, (Vector3D)c })
                {
                    writer.Write((float)v.X); writer.Write((float)v.Y); writer.Write((float)v.Z);
                }
            }
        }
        File.Move(tmp, file, true);
    }
}
record Clash(int A, int B, double Volume, double Gap, int Step);
record Result(Body[] Bodies, string File, string Error, Clash[] Hits = null, string Pdf = null, string Dxf = null, string Preview = null, string Scale = null, Body Flat = null, double[][] Outline = null, double[][] Bends = null, double Length = 0, StockCut[] Cuts = null, double[] Free = null, double[][] WallHandles = null, double[][][][] Regions = null, double[][][] FlatPaths = null);
class Kernel : IDisposable
{
    Process process;
    static readonly string Root = AppContext.BaseDirectory;
    public void Dispose()
    {
        if (process != null)
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
            process.Dispose(); process = null;
        }
    }
    public Result Run(object request)
    {
        try
        {
            if (process == null || process.HasExited)
            {
                Dispose();
                var start = new ProcessStartInfo(Path.Combine(Root, "runtime", "python.exe"))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    StandardInputEncoding = new System.Text.UTF8Encoding(false),
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                };
                start.ArgumentList.Add("-B"); start.ArgumentList.Add("-u"); start.ArgumentList.Add(Path.Combine(Root, "kernel.py"));
                process = Process.Start(start);
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            using var stop = timeout.Token.Register(() => { try { process?.Kill(); } catch { } });
            process.StandardInput.WriteLine(JsonSerializer.Serialize(request)); process.StandardInput.Flush();
            while (process.StandardOutput.ReadLine() is string line)
            {
                if (!line.StartsWith("@CAD@")) continue;
                var result = JsonSerializer.Deserialize<Result>(line[5..]);
                if (result.Error != null) throw new InvalidDataException(result.Error);
                return result;
            }
            throw new IOException("Open CASCADE");
        }
        catch (InvalidDataException) { throw; }
        catch { Dispose(); throw; }
    }
    public Result Regions(Sketch sketch,int[] ids=null,double distance=1,double offset=0)
    {
        List<double?[]> segments=[];
        var box=Rect.Empty;
        foreach(var e in sketch.Items)
        {
            box.Union(e.Bounds);
            if(e.Type==ShapeType.Circle) segments.Add([e.A.X,e.A.Y,e.Radius,null]);
            else if(e.Type==ShapeType.Line) segments.Add([e.A.X,e.A.Y,e.B.X,e.B.Y]);
            else
            {
                var r=e.Bounds;
                Point[] p=[r.TopLeft,r.TopRight,r.BottomRight,r.BottomLeft,r.TopLeft];
                for(int i=0;i<4;i++) segments.Add([p[i].X,p[i].Y,p[i+1].X,p[i+1].Y]);
            }
        }
        var o=sketch.World(new(),offset);
        var u=sketch.World(new(1,0),offset)-o;
        var v=sketch.World(new(0,1),offset)-o;
        var n=sketch.World(new(),offset+1)-o;
        return Run(new {op=ids==null?"Regions":"RegionTool",segments,ids,height=distance,
            bounds=new[]{box.Left,box.Top,box.Right,box.Bottom},
            matrix=new[]{u.X,v.X,n.X,o.X,u.Y,v.Y,n.Y,o.Y,u.Z,v.Z,n.Z,o.Z}});
    }
    public Body[] Extrude(Sketch sketch, int index, double distance, double offset,int[] regions=null)
    {
        if (index < 0 || index >= sketch.Items.Length || Math.Abs(distance) < .01 || Math.Abs(distance) > 10000 || Math.Abs(offset) > 20000) throw new InvalidDataException("profile");
        if(regions?.Length>0) return Regions(sketch,regions,distance,offset).Bodies;
        var e = sketch.Items[index];
        var outline = sketch.Outline(index);
        if (outline.Length < 3) throw new InvalidDataException("profile");
        var dir = sketch.World(new(), Math.Sign(distance)) - sketch.World(new(), 0);
        double[] Coord(Point p) { var v = sketch.World(p, offset); return [v.X, v.Y, v.Z]; }
        return Run(new
        {
            op = "Extrude",
            points = outline.Select(Coord),
            normal = new[] { dir.X, dir.Y, dir.Z },
            center = Coord(e.A),
            height = Math.Abs(distance),
            radius = e.Type == ShapeType.Circle ? e.Radius : 0
        }).Bodies;
    }
    public Body[] PullBoolean(string mode, Body[] targets, Body tool) => targets.Length == 1
        ? Combine(mode, targets[0], tool)
        : Run(new { op = "PullBoolean", mode, data = new[] { tool.Data }.Concat(targets.Select(b => b.Data)) }).Bodies;

    // 0 = disjoint, 1 = joinable contact, 2 = shared volume. Bounds only eliminate candidates.
    internal int[] Contacts(Body tool, Body[] parts)
    {
        var ids = Enumerable.Range(0, parts.Length).Where(i => Enumerable.Range(0, 3).All(axis =>
            parts[i].Bounds[axis] <= tool.Bounds[axis + 3] + 1e-7 && parts[i].Bounds[axis + 3] >= tool.Bounds[axis] - 1e-7)).ToArray();
        var result = new int[parts.Length];
        if (ids.Length == 0) return result;
        var hits = Run(new { op = "PullContacts", data = new[] { tool.Data }.Concat(ids.Select(i => parts[i].Data)) }).Free;
        for (int i = 0; i < ids.Length; i++) result[ids[i]] = (int)hits[i];
        return result;
    }
    public Body[] Combine(string op, Body target, Body tool) => Run(new { op, data = new[] { target.Data, tool.Data } }).Bodies;
    public Body[] Modify(string op, Body target, int[] ids, double size)
    {
        if (ids.Length == 0 || size < .001 || size > 10000) throw new InvalidDataException("edge");
        return Run(new { op, data = new[] { target.Data }, ids, size }).Bodies;
    }
    public Body[] Hole(Body target, Plane plane, double x, double y, double diameter)
    {
        if (diameter < .01 || diameter > 10000) throw new InvalidDataException("size");
        var sk = Sketch.Empty with { Plane = plane };
        var n = sk.World(new(), 1); var direction = (Vector3D)n;
        double min = double.MaxValue, max = double.MinValue;
        var v = target.XYZ;
        for (int i = 0; i < v.Length; i += 3)
        {
            var d = Vector3D.DotProduct(direction, new(v[i], v[i + 1], v[i + 2]));
            min = Math.Min(min, d); max = Math.Max(max, d);
        }
        var c = sk.World(new(x, y), min - 1);
        return Run(new { op = "Hole", data = new[] { target.Data }, center = new[] { c.X, c.Y, c.Z }, normal = new[] { n.X, n.Y, n.Z }, height = max - min + 2, radius = diameter / 2 }).Bodies;
    }
    public Body[] Import(string path)
    {
        if (new FileInfo(path).Length > 40000000) throw new InvalidDataException("limit");
        return Run(new { op = "Import", file = File.ReadAllBytes(path) }).Bodies;
    }
    public void Step(string path, Body[] parts)
    {
        var result = Run(new { op = "STEP", data = parts.Select(b => b.Data) });
        Atomic(path, Convert.FromBase64String(result.File));
    }
    public static void Atomic(string path, byte[] bytes)
    {
        Atomic(path, bytes, true);
    }
    public static void Atomic(string path, byte[] bytes, bool overwrite)
    {
        var tmp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid() + ".tmp");
        try { File.WriteAllBytes(tmp, bytes); File.Move(tmp, path, overwrite); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
record Frame(Sketch Sketch, Body[] Bodies, string Op, int Active, Design Plan = null);
record Entry(Sketch Sketch, int[] Ids, string Op, int Active, Variable[] Variables = null, int[] Steps = null, string[] Keys = null, Variant[] Variants = null, Occurrence[] Parts = null, SheetSettings Sheet = null, SheetSettings AssemblySheet = null, CamJob Cam = null, PrintJob Print = null);
record Project(int Version, string[] Data, Entry[] History, Feature[] Catalog = null)
{
    public static void Save(string path, IEnumerable<Frame> frames, bool overwrite = true)
    {
        var pool = new List<string>();
        int Id(Body b) { int i = pool.IndexOf(b.Data); if (i >= 0) return i; pool.Add(b.Data); return pool.Count - 1; }
        var catalog = new List<Feature>();
        var ids = new Dictionary<Feature, int>(ReferenceEqualityComparer.Instance);
        int Ref(Feature f) { if (ids.TryGetValue(f, out int i)) return i; catalog.Add(f); return ids[f] = catalog.Count - 1; }
        var rows = frames.Select(f => new Entry(f.Sketch, f.Bodies.Select(Id).ToArray(), f.Op, f.Active, f.Plan?.Variables, f.Plan?.Steps.Select(Ref).ToArray(), f.Plan?.Keys, f.Plan?.Variants, f.Plan?.Parts, f.Plan?.Sheet, f.Plan?.AssemblySheet, f.Plan?.Cam, f.Plan?.Print)).ToArray();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Project(9, pool.ToArray(), rows, catalog.ToArray()));
        if (bytes.Length > 80000000) throw new InvalidDataException("limit");
        Kernel.Atomic(path, bytes, overwrite);
    }
    public static Frame[] Read(string path, Kernel kernel)
    {
        if (new FileInfo(path).Length > 80000000) throw new InvalidDataException("limit");
        var p = JsonSerializer.Deserialize<Project>(File.ReadAllBytes(path));
        if (p.Version is not (3 or 4 or 5 or 6 or 7 or 8 or 9) || p.History.Length < 1) throw new InvalidDataException();
        foreach (var f in p.History)
        {
            f.Sketch.Check();
            if (f.Ids.Length > 100 || f.Active < -1 || f.Active >= f.Ids.Length || f.Ids.Any(i => i < 0 || i >= p.Data.Length)) throw new InvalidDataException();
        }
        var pool = p.Data.Length == 0 ? Array.Empty<Body>() : kernel.Run(new { op = "Load", data = p.Data }).Bodies;
        return p.History.Select(f =>
        {
            Design plan = null;
            if (f.Steps != null)
            {
                if (f.Keys.Length != f.Ids.Length || f.Steps.Length > 3000) throw new InvalidDataException();
                _ = new Parameters(f.Variables);
                plan = new Design(f.Variables, f.Steps.Select(i => p.Catalog[i]).ToArray(), f.Keys) { Variants = f.Variants ?? [], Parts = f.Parts ?? [], Sheet = f.Sheet, AssemblySheet = f.AssemblySheet, Cam = f.Cam, Print = f.Print };
                plan.Print?.Validate(); AssemblyModel.Matrices(plan.Parts, plan.Keys);
            }
            return new Frame(f.Sketch, f.Ids.Select(i => pool[i]).ToArray(), f.Op, f.Active, plan);
        }).ToArray();
    }
}
