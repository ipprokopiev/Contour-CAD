using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

// World units inside Contour are millimetres. Mesh imports never carry executable settings.
record TriMesh(double[] XYZ, int[] Faces)
{
    public int Count => Faces.Length / 3;
    public Point3D Vertex(int i) => new(XYZ[3 * i], XYZ[3 * i + 1], XYZ[3 * i + 2]);
    public Point3D[] Points() => Enumerable.Range(0, XYZ.Length / 3).Select(Vertex).ToArray();
    public static TriMesh From(IEnumerable<Point3D> vertices, int[] tris) => new(vertices.SelectMany(v => new[] { v.X, v.Y, v.Z }).ToArray(), tris);
    public TriMesh Transform(Matrix3D m)
    {
        var faces = Faces;
        if (m.Determinant < 0) { faces = Faces.ToArray(); for (int k = 0; k < faces.Length; k += 3) (faces[k], faces[k + 1]) = (faces[k + 1], faces[k]); }
        return From(Points().Select(p => m.Transform(p)), faces);
    }
    public void Validate()
    {
        if (XYZ == null || Faces == null || XYZ.Length < 9 || XYZ.Length % 3 != 0 || XYZ.Length > 1800000 || Faces.Length < 3 || Faces.Length % 3 != 0 || Count > 200000 ||
        XYZ.Any(x => !double.IsFinite(x) || Math.Abs(x) > 1e6) || Faces.Any(i => i < 0 || i >= XYZ.Length / 3)) throw new InvalidDataException("Невалидна мрежа или над 200 000 триъгълника / Invalid or oversized mesh");
    }
}
record MeshFile(string Name, TriMesh Mesh, int Color = 0);
static class MeshIO
{
    public static readonly string[] Colors = ["#2297BD", "#E4CA48", "#45AC88", "#506BBB", "#E9E8DB", "#ABB9C8"];
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F(double x) => x.ToString("R", Inv);
    static string V(Point3D p) => $"{F(p.X)} {F(p.Y)} {F(p.Z)}";
    static double Num(string s) => double.Parse(s, NumberStyles.Float, Inv);
    static string[] Words(string s) => s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
    static void Check(bool ok) { if (!ok) throw new InvalidDataException("Повредена или неподдържана мрежа / Invalid or unsupported mesh"); }
    public static MeshFile[] Read(string path, double unit = 1)
    {
        Check(new FileInfo(path).Length is > 0 and <= 64000000 && unit > 0 && double.IsFinite(unit));
        string ext = Path.GetExtension(path).ToLowerInvariant(), name = Path.GetFileNameWithoutExtension(path);
        if (ext == ".3mf") return ReadPackage(path);
        var points = new List<double>(); var faces = new List<int>(); var meshes = new List<MeshFile>();
        void Vertex(double x, double y, double z)
        {
            Check(points.Count < 1800000); points.Add(x * unit); points.Add(y * unit); points.Add(z * unit);
        }
        void Finish()
        {
            if (faces.Count == 0) return;
            var map = new Dictionary<int, int>(); var vertices = new List<double>();
            for (int i = 0; i < faces.Count; i++)
            {
                int id = faces[i];
                Check(id >= 0 && id < points.Count / 3);
                if (!map.TryGetValue(id, out var slot))
                {
                    slot = map.Count; map[id] = slot; vertices.Add(points[id * 3]); vertices.Add(points[id * 3 + 1]); vertices.Add(points[id * 3 + 2]);
                }
                faces[i] = slot;
            }
            var m = new TriMesh(vertices.ToArray(), faces.ToArray()); m.Validate();
            meshes.Add(new(name, m, meshes.Count % Colors.Length)); faces.Clear(); Check(meshes.Count <= 80);
        }
        if (ext == ".stl")
        {
            using var stream = File.OpenRead(path); using var br = new BinaryReader(stream);
            stream.Position = 80; uint count = stream.Length >= 84 ? br.ReadUInt32() : 0;
            if (count > 0 && stream.Length == 84 + 50L * count)
            {
                Check(count <= 200000);
                for (int t = 0; t < count; t++)
                {
                    stream.Position += 12;
                    for (int i = 0; i < 3; i++) { faces.Add(faces.Count); Vertex(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()); }
                    br.ReadUInt16();
                }
            }
            else
            {
                int onFace = -1;
                foreach (var line in File.ReadLines(path))
                {
                    var s = Words(line); if (s.Length == 0) continue;
                    switch (s[0].ToLowerInvariant())
                    {
                        case "solid": case "endsolid": case "outer": case "endloop": break;
                        case "facet": Check(onFace == -1); onFace = 0; break;
                        case "vertex": Check(s.Length == 4 && onFace >= 0 && onFace < 3); onFace++; faces.Add(faces.Count); Vertex(Num(s[1]), Num(s[2]), Num(s[3])); break;
                        case "endfacet": Check(onFace == 3); onFace = -1; break;
                        default: Check(false); break;
                    }
                }
                Check(onFace == -1);
            }
        }
        else if (ext == ".obj")
        {
            int total = 0;
            foreach (var line in File.ReadLines(path))
            {
                var s = Words(line.Split('#')[0]); if (s.Length < 2) continue;
                if (s[0] == "v") { Check(s.Length >= 4); Vertex(Num(s[1]), Num(s[2]), Num(s[3])); }
                if (s[0] is "o" or "g") { Finish(); name = string.Join(" ", s.Skip(1)); }
                if (s[0] == "f")
                {
                    Check(s.Length >= 4);
                    int Id(string token) { int n = int.Parse(token.Split('/')[0], Inv); return n < 0 ? points.Count / 3 + n : n - 1; }
                    for (int k = 3; k < s.Length; k++) { Check(++total <= 200000); faces.Add(Id(s[1])); faces.Add(Id(s[k - 1])); faces.Add(Id(s[k])); }
                }
            }
        }
        else Check(false);
        Finish(); Check(meshes.Count > 0); return meshes.ToArray();
    }
    static readonly XNamespace Core = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
    static MeshFile[] ReadPackage(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        long totalBytes = 0;
        XElement Xml(ZipArchiveEntry entry)
        {
            Check(entry != null && entry.Length <= 48000000 && (totalBytes += entry.Length) <= 64000000);
            using var s = entry.Open();
            using var reader = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 48000000 });
            return XElement.Load(reader);
        }
        var rel = Xml(zip.GetEntry("_rels/.rels"));
        var modelPath = rel.Elements().FirstOrDefault(e => ((string)e.Attribute("Type"))?.EndsWith("/3dmodel") == true)?.Attribute("Target")?.Value.TrimStart('/');
        Check(!string.IsNullOrEmpty(modelPath));
        XNamespace production = "http://schemas.microsoft.com/3dmanufacturing/production/2015/06";
        var docs = new Dictionary<string, XElement>();
        XElement Doc(string name)
        {
            Check(name.StartsWith("3D/", StringComparison.OrdinalIgnoreCase) && !name.Contains("..") && !name.Contains(':') && !name.Contains('\\'));
            if (docs.TryGetValue(name, out var cached)) return cached;
            var xml = Xml(zip.GetEntry(name));
            Check(xml.Name == Core + "model" && Words((string)xml.Attribute("requiredextensions") ?? "").All(prefix => xml.GetNamespaceOfPrefix(prefix) == production));
            docs[name] = xml; return xml;
        }
        var root = Doc(modelPath);
        double scale = ((string)root.Attribute("unit") ?? "millimeter") switch { "millimeter" => 1, "inch" => 25.4, "micron" => .001, "centimeter" => 10, "meter" => 1000, "foot" => 304.8, _ => throw new InvalidDataException("3MF unit") };
        var res = root.Element(Core + "resources") ?? throw new InvalidDataException("3MF");
        var indexes = new Dictionary<string, Dictionary<int, XElement>>();
        var palette = res.Elements(Core + "basematerials").ToDictionary(e => (int)e.Attribute("id"), e => e.Elements(Core + "base").Select(b => ((string)b.Attribute("displaycolor") ?? "").ToUpperInvariant()).ToArray());
        var output = new List<MeshFile>(); var active = new HashSet<(string, int)>(); int total = 0, calls = 0;
        void Instance(XElement item, Matrix3D parent, string file)
        {
            if (item.Attribute(production + "path") is XAttribute link) file = link.Value.TrimStart('/');
            if (!indexes.TryGetValue(file, out var objects))
            {
                var child = Doc(file); Check(((string)child.Attribute("unit") ?? "millimeter") == ((string)root.Attribute("unit") ?? "millimeter"));
                var resources = child.Element(Core + "resources") ?? throw new InvalidDataException("3MF");
                indexes[file] = objects = resources.Elements(Core + "object").ToDictionary(e => (int)e.Attribute("id"));
            }
            int id = (int)item.Attribute("objectid");
            Check(objects.ContainsKey(id) && active.Count < 32 && active.Add((file, id)) && ++calls <= 500 && output.Count < 80);
            var obj = objects[id]; var m = Matrix3D.Identity;
            if (item.Attribute("transform") is XAttribute value)
            {
                double[] a = Words(value.Value).Select(Num).ToArray(); Check(a.Length == 12);
                m = new(a[0], a[1], a[2], 0, a[3], a[4], a[5], 0, a[6], a[7], a[8], 0, a[9], a[10], a[11], 1);
                Check(m.HasInverse);
            }
            m.Append(parent);
            if (obj.Element(Core + "mesh") is XElement mesh)
            {
                var vertices = mesh.Element(Core + "vertices")?.Elements(Core + "vertex") ?? throw new InvalidDataException("3MF vertex");
                var tris = mesh.Element(Core + "triangles")?.Elements(Core + "triangle") ?? throw new InvalidDataException("3MF triangle");
                var pts = vertices.Select(v => new Point3D((double)v.Attribute("x"), (double)v.Attribute("y"), (double)v.Attribute("z"))).ToArray();
                var faces = tris.SelectMany(t => new[] { (int)t.Attribute("v1"), (int)t.Attribute("v2"), (int)t.Attribute("v3") }).ToArray();
                var raw = TriMesh.From(pts, faces); raw.Validate(); total += raw.Count; Check(total <= 200000);
                var data = raw.Transform(m); data.Validate(); int color = output.Count % Colors.Length;
                if (file == modelPath && obj.Attribute("pid") != null && palette.TryGetValue((int)obj.Attribute("pid"), out var p) && obj.Attribute("pindex") is XAttribute pi && (uint)(int)pi < p.Length)
                {
                    int found = Array.IndexOf(Colors, p[(int)pi]); if (found >= 0) color = found;
                }
                output.Add(new((string)obj.Attribute("name") ?? "3MF " + id, data, color));
            }
            else
            {
                var refs = obj.Element(Core + "components")?.Elements(Core + "component").ToArray();
                Check(refs != null && refs.Length > 0); foreach (var sub in refs) Instance(sub, m, file);
            }
            active.Remove((file, id));
        }
        var basis = Matrix3D.Identity; basis.Scale(new(scale, scale, scale));
        foreach (var item in root.Element(Core + "build")?.Elements(Core + "item") ?? []) Instance(item, basis, modelPath);
        Check(output.Count > 0); return output.ToArray();
    }
    public static byte[] Encode(MeshFile[] items, string kind)
    {
        Check(items.Length > 0 && items.Sum(x => x.Mesh.Count) <= 200000);
        foreach (var obj in items) obj.Mesh.Validate();
        if (kind == "3mf") return Package(items);
        using var output = new MemoryStream(); using var bin = new BinaryWriter(output, Encoding.ASCII, true);
        var text = new StringBuilder(); int offset = 1;
        if (kind == "stl")
        {
            byte[] header = new byte[80]; Encoding.ASCII.GetBytes("Contour CAD 0.9.22 | units=mm").CopyTo(header, 0); bin.Write(header); bin.Write(items.Sum(i => i.Mesh.Count));
        }
        else if (kind == "ascii") text.AppendLine("solid Contour_mm");
        else if (kind == "obj") text.AppendLine("# Contour CAD 0.9.22 | units=mm");
        else Check(false);
        foreach (var item in items)
        {
            var mesh = item.Mesh; var f = mesh.Faces; var pts = mesh.Points();
            if (kind == "obj")
            {
                text.AppendLine("o " + item.Name.Replace('\r', ' ').Replace('\n', ' '));
                foreach (var point in pts) text.AppendLine("v " + V(point));
                for (int i = 0; i < f.Length; i += 3) text.AppendLine($"f {f[i] + offset} {f[i + 1] + offset} {f[i + 2] + offset}");
                offset += pts.Length; continue;
            }
            for (int i = 0; i < f.Length; i += 3)
            {
                var a = pts[f[i]]; var b = pts[f[i + 1]]; var c = pts[f[i + 2]];
                var n = Vector3D.CrossProduct(b - a, c - a); Check(n.Length > 1e-12); n.Normalize();
                if (kind == "stl")
                {
                    foreach (var p in new[] { (Point3D)n, a, b, c }) { bin.Write((float)p.X); bin.Write((float)p.Y); bin.Write((float)p.Z); }
                    bin.Write((ushort)0);
                }
                else text.AppendLine($" facet normal {V((Point3D)n)}\n  outer loop\n   vertex {V(a)}\n   vertex {V(b)}\n   vertex {V(c)}\n  endloop\n endfacet");
            }
        }
        if (kind == "stl") return output.ToArray();
        if (kind == "ascii") text.AppendLine("endsolid Contour_mm");
        return Encoding.UTF8.GetBytes(text.ToString());
    }
    static byte[] Package(MeshFile[] items)
    {
        using var output = new MemoryStream();
        using (var z = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            void Part(string name, string text) { using var w = new StreamWriter(z.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write(text); }
            Part("[Content_Types].xml", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='model' ContentType='application/vnd.ms-package.3dmanufacturing-3dmodel+xml'/></Types>");
            Part("_rels/.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Target='/3D/3dmodel.model' Id='rel0' Type='http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel'/></Relationships>");
            using var model = z.CreateEntry("3D/3dmodel.model").Open(); using var w = XmlWriter.Create(model, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
            void Start(string tag) => w.WriteStartElement(tag, Core.NamespaceName);
            void End() => w.WriteEndElement();
            void Attr(string attr, object value) => w.WriteAttributeString(attr, Convert.ToString(value, Inv));
            Start("model"); Attr("unit", "millimeter"); Start("metadata"); Attr("name", "Application"); w.WriteString("Contour CAD 0.9.22"); End();
            Start("resources"); Start("basematerials"); Attr("id", 1);
            foreach (string c in Colors) { Start("base"); Attr("name", c); Attr("displaycolor", c); End(); }
            End();
            int id = 2;
            foreach (var obj in items)
            {
                Start("object"); Attr("id", id++); Attr("name", obj.Name); Attr("type", "model"); Attr("pid", 1); Attr("pindex", obj.Color);
                Start("mesh"); Start("vertices");
                foreach (var p in obj.Mesh.Points()) { Start("vertex"); Attr("x", F(p.X)); Attr("y", F(p.Y)); Attr("z", F(p.Z)); End(); }
                End(); Start("triangles"); var f = obj.Mesh.Faces;
                for (int i = 0; i < f.Length; i += 3) { Start("triangle"); Attr("v1", f[i]); Attr("v2", f[i + 1]); Attr("v3", f[i + 2]); End(); }
                End(); End(); End();
            }
            End(); Start("build"); for (int i = 0; i < items.Length; i++) { Start("item"); Attr("objectid", 2 + i); End(); }
            End(); End();
        }
        return output.ToArray();
    }
}
