using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

// Release contract: a stable vX.Y.Z tag, a matching ZIP and GitHub's SHA-256 digest.
partial record Release(Version Version, long Bytes, string Digest, bool Setup = false)
{
    internal const string Repo = "ipprokopiev/Contour-CAD";
    internal const string Page = "https://github.com/" + Repo + "/releases/latest";
    internal static readonly Version Installed = new(typeof(Release).Assembly.GetName().Version.ToString(3));
    internal string Folder => "Contour-" + Version;
    internal string Asset => Setup ? $"Contour-CAD-{Version}-Setup-x64.exe" : $"Contour-CAD-{Version}-win-x64.zip";
    internal string Url => $"https://github.com/{Repo}/releases/download/v{Version}/{Asset}";
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        MaxResponseContentBufferSize = 1024 * 1024,
        DefaultRequestHeaders = { { "User-Agent", "Contour-CAD/" + Installed } }
    };
    internal static Release Parse(string json, bool setup = false)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString();
        if (root.GetProperty("prerelease").GetBoolean() || root.GetProperty("draft").GetBoolean() ||
           tag == null || !Regex.IsMatch(tag, @"^v[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
           !Version.TryParse(tag[1..], out var v) || tag != "v" + v) throw new InvalidDataException("Release tag");
        var release = new Release(v, 0, null, setup);
        var assets = root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("name").GetString() == release.Asset).ToArray();
        if (assets.Length != 1) throw new InvalidDataException(release.Asset);
        var a = assets[0]; long size = a.GetProperty("size").GetInt64();
        string hash = a.GetProperty("digest").GetString();
        if (a.GetProperty("browser_download_url").GetString() != release.Url || size is <= 0 or > 536870912 ||
           hash == null || !Regex.IsMatch(hash, @"^sha256:[a-fA-F0-9]{64}\z"))
            throw new InvalidDataException("Release URL / size / SHA-256");
        return release with { Bytes = size, Digest = hash[7..] };
    }
    internal static async Task<Release> Latest(CancellationToken ct, bool setup = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        return Parse(await Client.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest", timeout.Token).ConfigureAwait(false), setup);
    }
    async Task<HttpResponseMessage> Download(CancellationToken ct, bool signature = false)
    {
        var next = new Uri(signature ? Url + ".sig" : Url);
        for (int i = 0; i < 4; i++)
        {
            var response = await Client.GetAsync(next, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) throw new HttpRequestException("HTTP " + (int)response.StatusCode);
                next = response.Headers.Location;
                if (next == null || !next.IsAbsoluteUri || next.Scheme != "https" || !next.IsDefaultPort || next.UserInfo != "" ||
                   next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com"))
                    throw new InvalidDataException("GitHub redirect");
            }
        }
        throw new InvalidDataException("GitHub redirects");
    }
    internal async Task<string> Install(string parent, IProgress<int> progress, CancellationToken ct)
    {
        if (Setup) throw new InvalidOperationException();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        using var response = await Download(timeout.Token).ConfigureAwait(false);
        using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        return await Unpack(input, parent, progress, timeout.Token).ConfigureAwait(false);
    }
    internal async Task<string> Unpack(Stream input, string parent, IProgress<int> progress, CancellationToken ct)
    {
        var target = Path.Combine(parent, Folder);
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException(target + " already exists / вече съществува");
        var staging = Path.Combine(parent, ".contour-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            using var zip = new FileStream(Path.Combine(staging, "package.zip"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buf = new byte[81920]; long received = 0; int last = -1;
            int n;
            while ((n = await input.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                received += n;
                if (received > Bytes) throw new InvalidDataException("Size");
                sha.AppendData(buf, 0, n);
                await zip.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                int percent = (int)(90 * received / Bytes);
                if (last != percent) progress?.Report(last = percent);
            }
            if (received != Bytes || !Convert.ToHexString(sha.GetHashAndReset()).Equals(Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 / size");
            zip.Position = 0;
            string root = Path.Combine(staging, Folder);
            using (var files = new ZipArchive(zip, ZipArchiveMode.Read, true))
            {
                if (files.Entries.Count is 0 or > 20000) throw new InvalidDataException("ZIP");
                long left = 2L * 1024 * 1024 * 1024;
                int count = 0;
                foreach (var entry in files.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    string path = entry.FullName;
                    if (!path.StartsWith(Folder + "/", StringComparison.Ordinal) || path.Contains('\\') || path.Contains(':') ||
                        path.TrimEnd('/').Split('/').Any(s => s.Length == 0 || s.EndsWith('.') || s.EndsWith(' ')) ||
                        (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 || (left -= entry.Length) < 0)
                        throw new InvalidDataException("ZIP path / size");
                    if (entry.Name.Length == 0) continue;
                    var dest = Path.GetFullPath(Path.Combine(staging, path));
                    if (!dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ZIP path");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using var source = entry.Open();
                    using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write);
                    long length = 0;
                    while ((n = source.Read(buf)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        if ((length += n) > entry.Length) throw new InvalidDataException("ZIP length");
                        output.Write(buf, 0, n);
                    }
                    if (length != entry.Length) throw new InvalidDataException("ZIP length");
                    int percent = 90 + 9 * (++count) / files.Entries.Count;
                    if (last != percent) progress?.Report(last = percent);
                }
            }
            foreach (string path in new[] { "Contour.exe", "Contour.dll", "Contour.runtimeconfig.json", "Contour.deps.json", "kernel.py", "runtime/python.exe" })
                if (!File.Exists(Path.Combine(root, path))) throw new InvalidDataException(path);
            if (System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(root, "Contour.dll")).Version.ToString(3) != Version.ToString())
                throw new InvalidDataException("Contour.dll version");
            ct.ThrowIfCancellationRequested();
            Directory.Move(root, target);
            progress?.Report(100);
            return Path.Combine(target, "Contour.exe");
        }
        finally
        {
            try { Directory.Delete(staging, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
