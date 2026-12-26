global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Media3D;
global using System.Windows.Input;
global using System.IO;
global using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

enum ShapeType { Line, Rectangle, Circle }
enum Rule { Free, Horizontal, Vertical, Square }
enum Plane { XY, XZ, YZ }

record Entity(ShapeType Type, Point A, Point B, Rule Constraint = Rule.Free)
{
    public Dimensions Links { get; init; }
    [JsonIgnore] public Vector Delta => B - A;
    [JsonIgnore] public double Radius => Delta.Length;
    [JsonIgnore]
    public Rect Bounds => Type == ShapeType.Circle
        ? new Rect(A.X - Radius, A.Y - Radius, 2 * Radius, 2 * Radius) : new Rect(A, B);

    public Entity Adjust(Point p, bool first = false)
    {
        Point anchor = first ? B : A;
        if (Constraint == Rule.Horizontal) p.Y = anchor.Y;
        if (Constraint == Rule.Vertical) p.X = anchor.X;
        if (Constraint == Rule.Square)
            p.Y = anchor.Y + Math.CopySign(Math.Abs(p.X - anchor.X), p.Y - anchor.Y);
        return first ? this with { A = p } : this with { B = p };
    }
    public bool Valid()
    {
        var box = Bounds;
        if (!Enum.IsDefined(Type) || !Enum.IsDefined(Constraint) ||
           !(Radius >= .005 && Radius <= 30000 && box.Left >= -20000 && box.Right <= 20000 &&
             box.Top >= -20000 && box.Bottom <= 20000)) return false;
        return Type switch
        {
            ShapeType.Circle => Constraint == Rule.Free && Radius <= 5000,
            ShapeType.Rectangle => box.Width is >= .01 and <= 10000 && box.Height is >= .01 and <= 10000 &&
                (Constraint == Rule.Free || Constraint == Rule.Square && Math.Abs(box.Width - box.Height) < 1e-8),
            _ => Radius >= .01 && (Constraint == Rule.Free || Constraint == Rule.Horizontal && A.Y == B.Y ||
                               Constraint == Rule.Vertical && A.X == B.X)
        };
    }
}

record Sketch(Plane Plane, Entity[] Items, int Profile, double Height, int Version = 2, Support Base = null)
{
    public bool SketchOnly { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Relation[] Relations { get; init; } = [];
    public static Sketch Empty => new(Plane.XY, [], -1, 25);
    public Sketch Add(Entity e) => this with { Items = [.. Items, e], Profile = Items.Length };
    public Sketch Remove(int i) => this with
    {
        Relations = Relations.Where(r => r.A != i && r.B != i && r.C != i).Select(r => r with { A = r.A > i ? r.A - 1 : r.A, B = r.B > i ? r.B - 1 : r.B, C = r.C > i ? r.C - 1 : r.C }).ToArray(),
        Items = Items.Where((_, k) => k != i).ToArray(),
        Profile = Profile == i ? -1 : Profile > i ? Profile - 1 : Profile
    };

    // Shared line endpoints form nodes. Propagate each changed coordinate only
    // through edges constrained along that coordinate.
    public Sketch Edit(int index, Entity next)
    {
        var old = Items[index];
        var copy = (Entity[])Items.Clone();
        if (old.Type == ShapeType.Line)
        {
            Dictionary<Point, double> Solve(bool x)
            {
                double Coord(Point p) => x ? p.X : p.Y;
                var values = new Dictionary<Point, double>();
                var graph = new Dictionary<Point, List<Point>>();
                void Join(Point a, Point b)
                {
                    if (!graph.TryGetValue(a, out var links)) graph[a] = links = [];
                    links.Add(b);
                }
                for (int i = 0; i < Items.Length; i++)
                {
                    var e = i == index ? next : Items[i];
                    if (e.Constraint != (x ? Rule.Vertical : Rule.Horizontal)) continue;
                    var edge = Items[i];
                    Join(edge.A, edge.B); Join(edge.B, edge.A);
                }
                void Push(Point node, double target)
                {
                    var pending = new Stack<Point>(); pending.Push(node);
                    while (pending.TryPop(out var p))
                    {
                        if (values.TryGetValue(p, out var v))
                        {
                            if (v != target) throw new InvalidDataException();
                            continue;
                        }
                        values[p] = target;
                        if (graph.TryGetValue(p, out var links)) foreach (var q in links) pending.Push(q);
                    }
                }
                Push(old.A, Coord(next.A)); Push(old.B, Coord(next.B));
                return values;
            }
            var xs = Solve(true); var ys = Solve(false);
            Point Move(Point p) => new(xs.GetValueOrDefault(p, p.X), ys.GetValueOrDefault(p, p.Y));
            for (int i = 0; i < copy.Length; i++)
                if (copy[i].Type == ShapeType.Line) copy[i] = copy[i] with { A = Move(copy[i].A), B = Move(copy[i].B) };
        }
        copy[index] = next;
        var result = this with { Items = copy };
        result.Check();
        return result;
    }
    public void Check()
    {
        if (Base != null && (Base.Border == null || Base.Border.Length % 2 != 0 || Math.Abs(Base.U.Length - 1) > 1e-6 || Math.Abs(Base.V.Length - 1) > 1e-6 || Math.Abs(Vector3D.DotProduct(Base.U, Base.V)) > 1e-6)) throw new InvalidDataException();
        if (Version != 2 || !Enum.IsDefined(Plane) || Items == null || Items.Length > 1000 ||
           Items.Any(e => e == null || !e.Valid()) || Profile < -1 || Profile >= Items.Length || !(Height >= .01 && Height <= 10000))
            throw new InvalidDataException();
    }
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        RespectRequiredConstructorParameters = true
    };
    public static Sketch Read(string file)
    {
        if (new FileInfo(file).Length > 4000000) throw new InvalidDataException();
        var data = File.ReadAllText(file);
        using var root = JsonDocument.Parse(data);
        Sketch doc;
        if (root.RootElement.TryGetProperty("Round", out var flag))
        {
            double D(string key) => root.RootElement.GetProperty(key).GetDouble();
            var w = D("Width"); var d = D("Depth");
            if (!(w >= .01 && w <= 10000 && d >= .01 && d <= 10000)) throw new InvalidDataException();
            doc = Empty.Add(flag.GetBoolean() ? new(ShapeType.Circle, new(), new(w / 2, 0)) :
                new(ShapeType.Rectangle, new(-w / 2, -d / 2), new(w / 2, d / 2))) with
            { Height = D("Height") };
        }
        else
        {
            if (root.RootElement.GetProperty("Version").GetInt32() != 2) throw new InvalidDataException();
            doc = JsonSerializer.Deserialize<Sketch>(data, Options);
        }
        doc.Check(); return doc;
    }
    public void Save(string path)
    {
        Check(); var tmp = path + Guid.NewGuid() + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
        File.Move(tmp, path, true);
    }
    public Point[] Outline(int index)
    {
        if (index < 0 || index >= Items.Length) return [];
        var e = Items[index]; var b = e.Bounds;
        if (e.Type == ShapeType.Rectangle) return [b.TopLeft, b.TopRight, b.BottomRight, b.BottomLeft];
        if (e.Type == ShapeType.Circle) return Enumerable.Range(0, 128).Select(i =>
        {
            var a = i * Math.PI / 64; return e.A + e.Radius * new Vector(Math.Cos(a), Math.Sin(a));
        }).ToArray();
        var points = new List<Point> { e.A };
        var current = e;
        var end = e.B;
        while (end != e.A)
        {
            if (points.Count >= Items.Length || points.Contains(end)) return [];
            points.Add(end);
            var edges = Items.Where(s => s.Type == ShapeType.Line && (s.A == end || s.B == end)).ToArray();
            if (edges.Length != 2) return [];
            current = ReferenceEquals(edges[0], current) ? edges[1] : edges[0];
            end = current.A == end ? current.B : current.A;
        }
        if (Items.Count(s => s.Type == ShapeType.Line && (s.A == end || s.B == end)) != 2) return [];
        return points.ToArray();
    }
    [JsonIgnore] public string Axes => Base == null ? Plane.ToString() : "UV";
    public Point3D World(Point p, double h) => Base != null ? Base.Origin + Base.U * p.X + Base.V * p.Y + Vector3D.CrossProduct(Base.U, Base.V) * h : Plane switch
    {
        Plane.XZ => new(p.X, -h, p.Y),
        Plane.YZ => new(h, p.X, p.Y),
        _ => new(p.X, p.Y, h)
    };
}
