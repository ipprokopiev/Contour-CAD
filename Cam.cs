using System.Text;
using System.Text.Json;

enum Milling { Pocket, RoundPocket, Face, Outer, RoundOuter, Inner, Bore }
record CutOp(Milling Kind, double X, double Y, double W, double H, double Depth);
record Fixture(double X, double Y, double W, double H, double Z);
record CamJob
{
    public const string Post = "Contour SIM 3X v1";
    public string Processor { get; init; } = Post;
    public string Source { get; init; } = "";
    public double Width { get; init; } = 120;
    public double Height { get; init; } = 80;
    public double Thickness { get; init; } = 16;
    public double Top { get; init; } = 0;
    public bool Center { get; init; }
    public double Safe { get; init; } = 10;
    public double Diameter { get; init; } = 8;
    public double Stick { get; init; } = 32;
    public double Flute { get; init; } = 20;
    public double Holder { get; init; } = 32;
    public double Feed { get; init; } = 600;
    public double Plunge { get; init; } = 120;
    public double Rpm { get; init; } = 9000;
    public double StepZ { get; init; } = 2;
    public double StepXY { get; init; } = 3;
    public double XTravel { get; init; } = 500;
    public double YTravel { get; init; } = 350;
    public double Below { get; init; } = 80;
    public double Above { get; init; } = 60;
    public double FeedLimit { get; init; } = 3000;
    public double RpmLimit { get; init; } = 18000;
    public double Rapid { get; init; } = 4000;
    public string Material { get; init; } = "DEMO";
    public Fixture[] Clamps { get; init; } = [new(0, 30, 10, 20, 6), new(110, 30, 10, 20, 6)];
    public CutOp[] Ops { get; init; } = [new(Milling.Pocket,60,40,64,40,6),
        new(Milling.Bore,15,12,8,8,12),new(Milling.Bore,105,12,8,8,12),new(Milling.Bore,105,68,8,8,12),new(Milling.Bore,15,68,8,8,12)];
    public static CamJob ForBody(Body b, string key)
    {
        var box = b.Bounds;
        double w = Math.Round(box[3] - box[0], 5), h = Math.Round(box[4] - box[1], 5), t = Math.Round(box[5] - box[2], 5);
        return new() { Source = key, Width = w + 20, Height = h + 20, Thickness = t, Clamps = [], Ops = [new(Milling.Outer, w / 2 + 10, h / 2 + 10, w, h, Math.Min(2, t))] };
    }
    public CutOp[] Holes(Body body)
    {
        var b = body.Bounds; var result = new List<CutOp>();
        foreach (var f in body.Faces.Where(f => f.Kind == "cylinder" && f.Internal))
        {
            var ids = Enumerable.Range(f.Start, f.End - f.Start).ToArray();
            if (ids.Length < 6) continue;
            double Min(int j) => ids.Min(i => body.XYZ[i * 3 + j]); double Max(int j) => ids.Max(i => body.XYZ[i * 3 + j]);
            double x = (Min(0) + Max(0)) / 2, y = (Min(1) + Max(1)) / 2;
            if (Math.Abs(Max(2) - b[5]) > .01 || Math.Abs(2 * f.Radius - Diameter) > .01 || ids.Any(i => Math.Abs(new Vector(body.XYZ[i * 3] - x, body.XYZ[i * 3 + 1] - y).Length - f.Radius) > .015)) continue;
            result.Add(new(Milling.Bore, Math.Round(x - (b[0] + b[3] - Width) / 2, 3), Math.Round(y - (b[1] + b[4] - Height) / 2, 3), Diameter, Diameter, Math.Round(b[5] - Min(2) + Top, 3)));
        }
        return result.Distinct().ToArray();
    }
}
record Motion(Point3D A, Point3D B, double Speed, bool Rapid, int Op, double EndTime);
record Finding(string Code, int Segment, double Fraction = 1);
class MillPlan
{
    public readonly CamJob Job;
    public readonly List<Motion> Path = [];
    public readonly List<Finding> Issues = [];
    public readonly StockMap Stock;
    public double Distance { get; private set; }
    public double Seconds => Path.Count == 0 ? 0 : Path[^1].EndTime;
    public double MaxGouge, MaxRest;
    readonly string signature;
    Point3D tip;
    int op;
    public bool Valid => Issues.Count == 0 && Path.Count > 0;
    public bool Matches(CamJob current) => signature == JsonSerializer.Serialize(current);
    public static string F(double x) => x.ToString("0.#####", CultureInfo.InvariantCulture);
    static void Check(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    void Problem(string code, int i) { if (!Issues.Any(e => e.Code == code)) Issues.Add(new(code, i)); }
    void Contact(string reason, int i, Motion m, Fixture box, double radius, double lift)
    {
        if (!Hits(m, box, radius, lift)) return;
        double l = 0, h = 1;
        for (int k = 0; k < 25; k++)
        {
            double f = (l + h) / 2;
            if (Hits(m with { B = m.A + f * (m.B - m.A) }, box, radius, lift)) h = f; else l = f;
        }
        int id = Issues.FindIndex(x => x.Code == reason);
        if (id < 0) Issues.Add(new(reason, i, h));
        else if (i == Issues[id].Segment && h < Issues[id].Fraction) Issues[id] = new(reason, i, h);
    }
    public MillPlan(CamJob j, Body target = null)
    {
        Job = j; signature = JsonSerializer.Serialize(j);
        Check(j.Processor == CamJob.Post, "Непознат постпроцесор / Unknown post");
        Check(!string.IsNullOrWhiteSpace(j.Material) && j.Material.Length <= 60, "Материал / Material");
        Check(j.Width >= 1 && j.Height >= 1 && j.Thickness >= .01 && j.Width <= 10000 && j.Height <= 10000 && j.Thickness <= 1000 && j.Top >= 0 && j.Top < j.Thickness, "Заготовка / Stock");
        Check(j.Ops is { Length: > 0 and <= 100 } && j.Clamps is { Length: <= 30 }, "1–100 операции, до 30 скоби / 1–100 operations, up to 30 clamps");
        Check(j.Diameter >= .1 && j.Diameter <= 250 && j.Flute > 0 && j.Stick >= j.Flute && j.Stick <= 1000 && j.Holder >= j.Diameter && j.Holder <= 1000, "Инструмент и държач / Tool and holder");
        Check(j.StepZ >= .01 && j.StepZ <= j.Flute && j.StepXY >= .01 && j.StepXY <= j.Diameter * .85, "Стъпки Z и XY (до 85% от Ø) / Step-down and step-over (max 85% Ø)");
        Check(new[] { j.Safe, j.XTravel, j.YTravel, j.Above, j.Below, j.FeedLimit, j.RpmLimit, j.Rapid, j.Feed, j.Plunge, j.Rpm }.All(x => x >= .01 && x <= 1e6) && j.Rpm >= 1 && j.Rpm == Math.Truncate(j.Rpm), "Липсващи или невалидни лимити и режими / Missing or invalid limits and speeds");
        Check(j.Clamps.All(c => c.W > 0 && c.H > 0 && c.Z > 0 && new[] { c.X, c.Y, c.W, c.H, c.Z }.All(n => Math.Abs(n) <= 50000)), "Скоби / Fixtures");
        Check(j.Source == "" || target != null, "Липсва изходното тяло / Missing CAD source");
        if (j.Width > j.XTravel || j.Height > j.YTravel || j.Safe > j.Above || j.Thickness > j.Below) Problem("axis", 0);
        if (j.Rpm > j.RpmLimit || Math.Max(j.Feed, j.Plunge) > j.FeedLimit) Problem("speed", 0);
        if (target != null)
        {
            var b = target.Bounds;
            if (b[3] - b[0] > j.Width + .0001 || b[4] - b[1] > j.Height + .0001 || b[5] - b[2] + j.Top > j.Thickness + .0001) Problem("stock", 0);
        }
        tip = new(j.Center ? j.Width / 2 : 0, j.Center ? j.Height / 2 : 0, j.Safe);
        for (op = 0; op < j.Ops.Length; op++) Generate(j.Ops[op]);
        Move(tip.X, tip.Y, j.Safe, false);
        Check(Path.Count > 0, "Няма траектория / Empty path");
        Stock = new StockMap(j, target);
        if (j.Diameter < Math.Max(Stock.DX, Stock.DY) * 2) Problem("resolution", 0);
        for (int i = 0; i < Path.Count; i++) Stock.Cut(Path[i], i);
        if (Stock.Removed <= 0) Problem("empty", 0);
        if (target != null)
        {
            for (int i = 0; i < Stock.Level.Length; i++)
            {
                MaxGouge = Math.Max(MaxGouge, Stock.Target[i] - Stock.Level[i]);
                MaxRest = Math.Max(MaxRest, Stock.Level[i] - Stock.Target[i]);
            }
            if (MaxGouge > .03) Problem("gouge", Stock.GougeAt);
        }
    }
    static bool Hits(Motion m, Fixture box, double radius, double lift)
    {
        if (Math.Min(m.A.Z, m.B.Z) + lift > box.Z + 1e-6) return false;
        // Every segment is either horizontal or vertical.
        double x = box.X, y = box.Y, X = x + box.W, Y = y + box.H;
        bool Inside(Point3D p) => Math.Pow(p.X - Math.Clamp(p.X, x, X), 2) + Math.Pow(p.Y - Math.Clamp(p.Y, y, Y), 2) <= radius * radius;
        if (Inside(m.A) || Inside(m.B)) return true;
        double u = 0, v = 1;
        bool Slab(double a, double b, double low, double high)
        {
            if (a == b) return a >= low && a <= high;
            double p = (low - a) / (b - a), q = (high - a) / (b - a);
            u = Math.Max(u, Math.Min(p, q)); v = Math.Min(v, Math.Max(p, q)); return u <= v;
        }
        if (Slab(m.A.X, m.B.X, x, X) && Slab(m.A.Y, m.B.Y, y, Y)) return true;
        foreach (double a in new[] { x, X }) foreach (double b in new[] { y, Y }) if (StockMap.Distance2(a, b, m) <= radius * radius) return true;
        return false;
    }
    void Move(double x, double y, double z, bool rapid = false)
    {
        var j = Job;
        var p = new Point3D(Math.Round(x, 5), Math.Round(y, 5), Math.Round(z, 5));
        double length = (p - tip).Length; if (length < 1e-7) return;
        Check(Path.Count < 35000, "Твърде много движения / Move limit");
        var speed = rapid ? j.Rapid : tip.Z != p.Z ? j.Plunge : j.Feed;
        var m = new Motion(tip, p, speed, rapid, op, Seconds + 60 * length / speed);
        int i = Path.Count;
        if (Math.Abs(p.X - j.Width / 2) > j.XTravel / 2 || Math.Abs(p.Y - j.Height / 2) > j.YTravel / 2 || p.Z > j.Above || p.Z < -j.Below) Problem("axis", i);
        if (-p.Z > j.Flute + .00001 || -p.Z >= j.Stick) Problem("reach", i);
        if (rapid && Math.Min(p.Z, tip.Z) < j.Safe - 1e-5) Problem("rapid", i);
        foreach (var box in j.Clamps)
        {
            if (!Issues.Any(v => v.Code == "clamp" && v.Segment < i)) Contact("clamp", i, m, box, j.Diameter / 2, 0);
            if (!Issues.Any(v => v.Code == "holder" && v.Segment < i)) Contact("holder", i, m, box, j.Holder / 2, j.Stick);
        }
        Distance += length; Path.Add(m); tip = p;
    }
    void Generate(CutOp c)
    {
        var j = Job; double r = j.Diameter / 2, x = c.X, y = c.Y;
        Check(Enum.IsDefined(c.Kind) && c.Depth >= .01 && c.Depth <= j.Thickness + .000001 && Math.Abs(x) <= 50000 && Math.Abs(y) <= 50000, "Дълбочина или позиция / Depth or position");
        bool face = c.Kind == Milling.Face, bore = c.Kind == Milling.Bore, round = c.Kind is Milling.RoundPocket or Milling.RoundOuter, outer = c.Kind is Milling.Outer or Milling.RoundOuter;
        double w = face ? j.Width : bore ? j.Diameter : c.W, h = face ? j.Height : bore ? j.Diameter : round ? w : c.H;
        if (face) { x = j.Width / 2; y = j.Height / 2; }
        Check(w > 0 && h > 0 && x - w / 2 >= -1e-5 && x + w / 2 <= j.Width + 1e-5 && y - h / 2 >= -1e-5 && y + h / 2 <= j.Height + 1e-5, "Контур извън заготовката / Feature outside stock");
        Check(face || outer || bore || Math.Min(w, h) > j.Diameter + .001, "Инструментът е твърде голям / Tool too large");
        int passes = (int)Math.Ceiling(c.Depth / j.StepZ);
        Check(passes <= 1000, "Над 1000 нива / More than 1000 levels");
        for (int layer = 1; layer <= passes; layer++)
        {
            double z = -Math.Min(c.Depth, layer * j.StepZ);
            void Start(double a, double b)
            {
                Move(tip.X, tip.Y, j.Safe);
                Move(a, b, j.Safe, true);
                Move(a, b, z);
            }
            void Cut(double a, double b) => Move(a, b, z);
            if (bore) { Start(x, y); continue; }
            if (round)
            {
                double radius = w / 2 + (outer ? r : -r);
                int count = outer ? 1 : (int)Math.Ceiling(radius / j.StepXY);
                if (outer) Start(x + radius, y); else Start(x, y);
                for (int ring = 1; ring <= count; ring++)
                {
                    double rad = radius * ring / count; Cut(x + rad, y);
                    int n = Math.Max(36, (int)Math.Ceiling(Math.PI * Math.Sqrt(rad / .01)));
                    for (int i = 1; i <= n; i++) { double angle = 2 * Math.PI * i / n; Cut(x + rad * Math.Cos(angle), y + rad * Math.Sin(angle)); }
                }
                continue;
            }
            double offset = face ? 0 : outer ? r : -r;
            double left = x - w / 2 - offset, right = x + w / 2 + offset, low = y - h / 2 - offset, high = y + h / 2 + offset;
            Start(left, low);
            if (c.Kind is Milling.Face or Milling.Pocket)
            {
                int rows = (int)Math.Ceiling((high - low) / j.StepXY);
                for (int i = 0; i <= rows; i++)
                {
                    double yy = low + (high - low) * i / rows;
                    Cut(i % 2 == 0 ? left : right, yy); Cut(i % 2 == 0 ? right : left, yy);
                }
                Cut(left, high); Cut(left, low);
            }
            Cut(right, low); Cut(right, high); Cut(left, high); Cut(left, low);
        }
    }
    public string Program(CamJob current)
    {
        Check(Valid && Matches(current), "Неактуално или блокирано / Stale or blocked");
        var j = Job; int prev = -1;
        var lines = new List<string> { "(CONTOUR SIM 3X V1 - SIMULATION ONLY - NOT MACHINE QUALIFIED)", "(START AT G54 X0 Y0 Z" + F(j.Safe) + " - FLAT END D" + F(j.Diameter) + ")", "G21 G17 G90 G94 G54", "G0 Z" + F(j.Safe), "M3 S" + F(j.Rpm) };
        foreach (var m in Path)
        {
            if (prev != m.Op) { prev = m.Op; lines.Add(prev < j.Ops.Length ? $"(OP {prev + 1} {j.Ops[prev].Kind})" : "(RETRACT)"); }
            var b = m.B;
            lines.Add((m.Rapid ? "G0" : "G1") + " X" + F(b.X - (j.Center ? j.Width / 2 : 0)) + " Y" + F(b.Y - (j.Center ? j.Height / 2 : 0)) + " Z" + F(b.Z) + (m.Rapid ? "" : " F" + F(m.Speed)));
        }
        lines.Add("M5"); lines.Add("M30");
        return string.Join("\r\n", lines) + "\r\n";
    }
}

