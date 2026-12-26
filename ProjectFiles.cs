using Microsoft.Win32;
using System.Text.Json;
using System.Text.RegularExpressions;

record RecentProject(string FileName, DateTime UsedUtc, byte[] Preview);
sealed class RecentProjects(string file)
{
    internal const int Limit = 12;
    internal static readonly RecentProjects Local = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContourCAD", "recent-v1.json"));
    internal RecentProject[] List()
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 12 * 1024 * 1024) return [];
            var saved = JsonSerializer.Deserialize<RecentProject[]>(File.ReadAllBytes(file)) ?? [];
            return saved.Where(p => p != null && !string.IsNullOrWhiteSpace(p.FileName) && Path.IsPathFullyQualified(p.FileName)
                && ProjectFiles.IsProject(p.FileName)).DistinctBy(p => p.FileName, StringComparer.OrdinalIgnoreCase).Take(Limit).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or JsonException) { return []; }
    }
    void Write(IEnumerable<RecentProject> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        Kernel.Atomic(file, JsonSerializer.SerializeToUtf8Bytes(entries.Take(Limit).ToArray()));
    }
    internal void Remember(string path, byte[] image)
    {
        var entry = new RecentProject(Path.GetFullPath(path), DateTime.UtcNow, image);
        Write(List().Where(p => !string.Equals(entry.FileName, p.FileName, StringComparison.OrdinalIgnoreCase)).Prepend(entry));
    }
    internal void Forget(string path) => Write(List().Where(p => !string.Equals(path, p.FileName, StringComparison.OrdinalIgnoreCase)));
}

static class ProjectFiles
{
    internal const string Extension = ".contour9";
    internal const string Filter = "Contour CAD|*.contour9;*.contour8;*.contour7;*.contour6;*.contour5;*.contour4;*.contour3;*.contour2;*.contour0";
    internal static bool IsProject(string path) => Regex.IsMatch(Path.GetExtension(path), @"^\.contour[02-9]\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static string FileTitle(string raw)
    {
        var name = raw.Trim();
        if (name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) name = name[..^Extension.Length];
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (name.Length > 160 || name.EndsWith('.') || name.EndsWith(' ') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
           Regex.IsMatch(name.Split('.')[0].TrimEnd(), @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return null;
        return name + Extension;
    }
    internal static bool Example(string file) => Path.GetFullPath(file).StartsWith(
        Path.Combine(AppContext.BaseDirectory, "Examples") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    internal static Frame[] Read(string file, Kernel kernel)
    {
        if (!IsProject(file)) throw new InvalidDataException("Contour CAD");
        if (Path.GetExtension(file).ToLowerInvariant() is ".contour0" or ".contour2") return [new(Sketch.Read(file), [], "Start", -1)];
        return Project.Read(file, kernel);
    }
}
enum NewKind { Sketch, Part, Sheet, Frame, Print }

partial class Studio
{
    string currentFile;
    DateTime diskTime;
    internal RecentProjects recents = RecentProjects.Local;
    void Welcome(bool initial)
    {
        if (busy) return;
        bool oldLanguage = en, oldTheme = dark;
        var dialog = new StartWindow(this, initial) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            if (initial) Close();
            else if (oldLanguage != en || oldTheme != dark) { if (model) ShowScene(false); else Refresh(); }
            return;
        }
        layout.IsEnabled = true;
        Adopt(dialog.Frames, dialog.ChosenPath);
        Guard(() =>
        {
            switch (dialog.Choice)
            {
                case NewKind.Part: ShowModel(); break;
                case NewKind.Sheet: OpenMetal(false); break;
                case NewKind.Frame: OpenMetal(true); break;
                case NewKind.Print: OpenPrint(); break;
                default: if (design.Print != null && bodies.Length == 0) OpenPrint(); break;
            }
        });
    }
    internal Frame[] CreateProject(string path, NewKind kind, Plane plane)
    {
        if (!string.Equals(Path.GetFileName(path), ProjectFiles.FileTitle(Path.GetFileName(path)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("File name");
        var sketch = Sketch.Empty with { Plane = plane, SketchOnly = kind==NewKind.Sketch };
        if (kind == NewKind.Part) sketch = sketch.Add(new(ShapeType.Rectangle, new(-30, -20), new(30, 20))) with { Height = 20 };
        Frame first = new(sketch, [], "Start", -1, Design.Empty);
        if (kind is NewKind.Sheet or NewKind.Frame)
        {
            bool frame = kind == NewKind.Frame;
            var spec = frame ? new MetalSpec { Height = 0, Shelf = 0, Cross = 0, Weld = 0 } : MetalSpec.Blank;
            var feature = spec.Make(frame);
            var built = Build(Design.Empty with { Steps = [feature] }, sketch);
            first = new(sketch, built.Bodies, feature.Op, built.Active, built.Design);
        }
        if (kind == NewKind.Print) first = new(sketch, [], "Print", -1, Design.Empty with { Print = new PrintJob([]) });
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Project.Save(path, [first], overwrite: false);
        return [first];
    }
    internal void Adopt(Frame[] frames, string path)
    {
        LoadFrames(frames, Path.GetFileName(path));
        Track(path);
    }
    void Track(string path)
    {
        currentFile = Path.GetFullPath(path);
        diskTime = File.GetLastWriteTimeUtc(currentFile);
        byte[] image = null;
        try { image = ProjectImage.Make(Current); } catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
        try { recents.Remember(currentFile, image); }
        catch (Exception e) { status.Text = L("Историята не можа да се запише. ", "Unable to save recent files. ") + e.Message; }
    }
    void Open()
    {
        var f = new OpenFileDialog { Filter = "Contour CAD / STEP / Mesh|" + ProjectFiles.Filter.Split('|')[1] + ";*.step;*.stp;*.stl;*.obj;*.3mf|" + ProjectFiles.Filter + "|Mesh · mm|*.stl;*.obj;*.3mf" };
        if (f.ShowDialog(this) != true) return;
        var path = f.FileName;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".stl" or ".obj" or ".3mf") { OpenPrint(path); return; }
        if (ext is ".step" or ".stp") { Import(path); return; }
        if (!Discard()) return;
        Work(() => ProjectFiles.Read(path, kernel), frames => Adopt(frames, path));
    }
    void Save()
    {
        if (currentFile == null || ProjectFiles.Example(currentFile) || !currentFile.EndsWith(ProjectFiles.Extension, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(currentFile) || File.GetLastWriteTimeUtc(currentFile) != diskTime) { SaveAs(); return; }
        WriteProject(currentFile);
    }
    void SaveAs()
    {
        var picker = new SaveFileDialog
        {
            Filter = "Contour CAD|*.contour9",
            DefaultExt = ProjectFiles.Extension,
            AddExtension = true,
            OverwritePrompt = true,
            FileName = Path.GetFileNameWithoutExtension(name)
        };
        if (currentFile != null && !ProjectFiles.Example(currentFile)) picker.InitialDirectory = Path.GetDirectoryName(currentFile);
        if (picker.ShowDialog(this) != true) return;
        if (!picker.FileName.EndsWith(ProjectFiles.Extension, StringComparison.OrdinalIgnoreCase) ||
           ProjectFiles.FileTitle(Path.GetFileName(picker.FileName)) == null)
            throw new InvalidDataException(L("Изберете име с разширение .contour9.", "Choose a name ending in .contour9."));
        WriteProject(picker.FileName);
    }
    internal void WriteProject(string path)
    {
        Project.Save(path, Frames());
        saved = Current; name = Path.GetFileName(path); Refresh(); Track(path);
    }
}
