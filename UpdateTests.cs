using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

static partial class Tests
{
    static void UpdateTests(bool live)
    {
        Check(Studio.Offline(new System.Net.Http.HttpRequestException("offline")));
        Check(Studio.Offline(new TaskCanceledException()));
        Check(!Studio.Offline(new InvalidDataException("signature")));
        Check(!Studio.Offline(new System.Net.Http.HttpRequestException("server",null,System.Net.HttpStatusCode.Forbidden)));
        Check(!Studio.MayStart(new Version(0,9,16),null));
        Check(!Studio.MayStart(new Version(0,9,16),new Version(0,10,0)));
        Check(Studio.MayStart(new Version(0,9,16),new Version(0,9,16)));
        Check(Studio.MayStart(new Version(0,9,16),new Version(0,9,14)));
        if (live)
        {
            var latest = Release.Latest(default).GetAwaiter().GetResult();
            Check(latest.Version >= Release.Installed);
            var app = latest.Install(Directory.GetCurrentDirectory(), null, default).GetAwaiter().GetResult();
            Check(File.Exists(app)); Check(File.Exists(Path.Combine(latest.Folder, "Examples", "Cube20.contour9")));
            var installer = Release.Latest(default, true).GetAwaiter().GetResult();
            Check(installer.Setup && installer.Version == latest.Version);
            var file = installer.StageInstaller(Directory.GetCurrentDirectory(), null, default).GetAwaiter().GetResult();
            using (installer.VerifiedFile(file)) { Check(File.Exists(file)); }
            File.WriteAllText("release.txt", latest.Url + Environment.NewLine + latest.Digest + Environment.NewLine + installer.Url + Environment.NewLine + installer.Digest);
            return;
        }
        var release = new Release(Release.Installed, 0, "");
        string Manifest(Release r) => JsonSerializer.Serialize(new
        {
            tag_name = "v" + r.Version,
            draft = false,
            prerelease = false,
            assets = new[] { new { name = r.Asset, size = r.Bytes, browser_download_url = r.Url, digest = "sha256:" + r.Digest } }
        });
        byte[] Package(string extra = null, bool complete = true)
        {
            using var memory = new MemoryStream();
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                foreach (string file in new[] { "Contour.exe", "Contour.dll", "Contour.deps.json", "Contour.runtimeconfig.json", "kernel.py", "runtime/python.exe" })
                {
                    if (!complete && file == "Contour.exe") continue;
                    using var stream = zip.CreateEntry(release.Folder + "/" + file).Open();
                    if (file == "Contour.dll") stream.Write(File.ReadAllBytes(typeof(Release).Assembly.Location));
                    else stream.WriteByte(42);
                }
                if (extra != null) zip.CreateEntry(extra);
            }
            return memory.ToArray();
        }
        Release Pack(byte[] bytes) => release with { Bytes = bytes.Length, Digest = Convert.ToHexString(SHA256.HashData(bytes)) };
        string Extract(Release r, byte[] bytes, CancellationToken cancel = default) => r.Unpack(new MemoryStream(bytes), Directory.GetCurrentDirectory(), null, cancel).GetAwaiter().GetResult();
        var data = Package();
        var good = Pack(data); var json = Manifest(good);
        var setup = good with { Setup = true };
        Check(Release.Parse(Manifest(setup), true) == setup);
        Reject(() => Release.Parse(json, true));
        Reject(() => Release.Parse(Manifest(setup)));
        Reject(() => setup.VerifySignature(new byte[64]));
        Reject(() => setup.VerifySignature(new byte[63]));
        var prefs = new AutomaticUpdates("settings");
        Check(prefs.Enabled);
        prefs.SetEnabled(false); Check(!new AutomaticUpdates("settings").Enabled);
        prefs.SetEnabled(true); Check(new AutomaticUpdates("settings").Enabled);
        var cache = Path.Combine("settings", "Updates");
        Directory.CreateDirectory(cache);
        var old = Path.Combine(cache, setup.Asset);
        var future = Path.Combine(cache, "Contour-CAD-99.0.0-Setup-x64.exe");
        File.WriteAllText(old, "old"); File.WriteAllText(future, "new");
        prefs.CleanInstalledPackages(); Check(!File.Exists(old) && File.Exists(future));
        var testSetup = Environment.GetEnvironmentVariable("CONTOUR_TEST_SETUP");
        if (!string.IsNullOrEmpty(testSetup))
        {
            using var input = File.OpenRead(testSetup);
            var signed = setup with { Bytes = input.Length, Digest = Convert.ToHexString(SHA256.HashData(input)) };
            var signature = File.ReadAllBytes(testSetup + ".sig");
            signed.VerifySignature(signature);
            using (signed.VerifiedFile(testSetup)) { Check(signed.Asset == Path.GetFileName(testSetup)); }
            var changed = signed with { Digest = new string('a', 64) };
            Reject(() => changed.VerifySignature(signature));
            Reject(() => changed.VerifiedFile(testSetup));
            Reject(() => (signed with { Version = new Version(0, 9, 0) }).VerifySignature(signature));
        }
        Check(Release.Parse(json) == good);
        Check(Release.Parse(Manifest(good with { Version = new Version(0, 10, 0) })).Version > new Version(0, 9, 10));
        Reject(() => Release.Parse(json.Replace("github.com", "example.org")));
        Reject(() => Release.Parse(json.Replace("sha256:", "md5:")));
        Reject(() => Release.Parse(json.Replace("false", "true")));
        Reject(() => Release.Parse(json.Replace("v" + good.Version, "v1.0.0-rc1")));
        Reject(() => Release.Parse(Manifest(good with { Bytes = 0 })));
        Reject(() => Extract(good with { Digest = new string('0', 64) }, data));
        Reject(() => Extract(good, data[..^5]));
        Reject(() => Extract(good with { Bytes = 3 }, data));
        foreach (string name in new[] { good.Folder + "/../../outside", "other/app.exe", good.Folder + "/bad:stream", good.Folder + "/..\\outside" })
        {
            var bad = Package(name); Reject(() => Extract(Pack(bad), bad));
        }
        var incomplete = Package(complete: false); Reject(() => Extract(Pack(incomplete), incomplete));
        try { Extract(good, data, new CancellationToken(true)); throw new Exception("Cancellation"); } catch (OperationCanceledException) { Check(true); }
        Check(!File.Exists("outside") && !Directory.Exists(good.Folder) && !Directory.EnumerateDirectories(".", ".contour-*").Any());
        Check(File.Exists(Extract(good, data)));
        try { Extract(good, data); throw new Exception("Overwrite"); } catch (IOException) { Check(true); }
    }
}
