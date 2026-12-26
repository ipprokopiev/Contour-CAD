using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

partial record Release
{
    internal void VerifySignature(byte[] signature)
    {
        if (!Setup || signature.Length != 64) throw new InvalidDataException("Setup signature");
        using var pem = new StreamReader(typeof(Release).Assembly.GetManifestResourceStream("Contour.UpdateKey"));
        using var key = ECDsa.Create();
        key.ImportFromPem(pem.ReadToEnd());
        var message = Encoding.UTF8.GetBytes(Asset + "\n" + Digest.ToLowerInvariant());
        if (!key.VerifyData(message, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new InvalidDataException("Setup signature");
    }

    // The returned read lock stays open through Process.Start. Recheck even a
    // previously downloaded package just before handing it to Windows.
    internal FileStream VerifiedFile(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (!Setup || file.Length != Bytes ||
                !Convert.ToHexString(SHA256.HashData(file)).Equals(Digest, StringComparison.OrdinalIgnoreCase) ||
                FileVersionInfo.GetVersionInfo(path).FileVersion?.Trim() != Version + ".0")
                throw new InvalidDataException("Setup version / size / SHA-256");
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    internal async Task<string> StageInstaller(string directory, IProgress<int> progress, CancellationToken ct)
    {
        if (!Setup) throw new InvalidOperationException();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var token = timeout.Token;
        using (var response = await Download(token, true).ConfigureAwait(false))
        {
            using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            byte[] signature = new byte[64];
            await input.ReadExactlyAsync(signature, token).ConfigureAwait(false);
            if (await input.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0) throw new InvalidDataException("Signature length");
            VerifySignature(signature);
        }
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, Asset);
        if (File.Exists(target))
        {
            try { using var valid = VerifiedFile(target); return target; }
            catch (InvalidDataException) { /* Replace a damaged cache entry only after a successful download. */ }
        }
        var temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            using var download = await Download(token).ConfigureAwait(false);
            using var source = await download.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920]; long received = 0; int last = -1, n;
                while ((n = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    if ((received += n) > Bytes) throw new InvalidDataException("Size");
                    await output.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                    int percent = (int)(99 * received / Bytes);
                    if (percent != last) progress?.Report(last = percent);
                }
            }
            using (VerifiedFile(temp)) { }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target, true);
            return target;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

enum UpdateState { Idle, Checking, Current, Available, Downloading, Ready, Failed }

sealed class AutomaticUpdates
{
    internal const string AppMutex = "ContourCAD.Installed.v1";
    readonly string root;
    string Flag => Path.Combine(root, "automatic-off");
    string Cache => Path.Combine(root, "Updates");
    internal bool Enabled => !File.Exists(Flag);
    internal Release Candidate { get; private set; }
    internal UpdateState State { get; private set; }
    internal bool Busy => State is UpdateState.Checking or UpdateState.Downloading;
    internal int Percent { get; private set; }
    internal event Action Changed;
    CancellationTokenSource pending;
    string path;
    bool manual;

    internal AutomaticUpdates(string folder = null)
    {
        root = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContourCAD");
    }
    void Change(UpdateState state) { State = state; Changed?.Invoke(); }
    internal void Stop() => pending?.Cancel();
    internal void CleanInstalledPackages()
    {
        try
        {
            if (!Directory.Exists(Cache)) return;
            foreach (var file in Directory.EnumerateFiles(Cache, "Contour-CAD-*-Setup-x64.exe"))
            {
                var name = Path.GetFileName(file);
                if (name.Length > "Contour-CAD--Setup-x64.exe".Length && Version.TryParse(name["Contour-CAD-".Length..^"-Setup-x64.exe".Length], out var v) &&
                    v <= Release.Installed && name == $"Contour-CAD-{v}-Setup-x64.exe") File.Delete(file);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    internal void SetEnabled(bool value)
    {
        Directory.CreateDirectory(root);
        if (value) File.Delete(Flag);
        else
        {
            Kernel.Atomic(Flag, Encoding.ASCII.GetBytes("off"));
            Stop();
            path = null;
            if (!Busy) Change(UpdateState.Idle);
        }
    }

    // All state changes are dispatched on the WPF UI thread. Only file and
    // network operations run in the background. No open project is closed.
    internal async Task Check(bool download = false)
    {
        if (Busy || State == UpdateState.Ready) return;
        using var cancel = new CancellationTokenSource();
        pending = cancel;
        var token = cancel.Token;
        try
        {
            Percent = 0;
            Change(UpdateState.Checking);
            Candidate = await Release.Latest(token, true);
            token.ThrowIfCancellationRequested();
            if (Candidate.Version <= Release.Installed) { Change(UpdateState.Current); return; }
            if (!download && !Enabled) { Change(UpdateState.Available); return; }
            manual = download;
            Change(UpdateState.Downloading);
            var meter = new Progress<int>(p => { if (pending == cancel && State == UpdateState.Downloading) { Percent = p; Changed?.Invoke(); } });
            var file = await Task.Run(() => Candidate.StageInstaller(Cache, meter, token), token);
            token.ThrowIfCancellationRequested();
            path = file;
            Percent = 100; Change(UpdateState.Ready);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Change(UpdateState.Idle); }
        catch (Exception ex) { Log(ex); Change(UpdateState.Failed); }
        finally { pending = null; }
    }

    internal void ApplyAfterExit()
    {
        if (State != UpdateState.Ready || path == null || Candidate.Version <= Release.Installed || (!manual && !Enabled)) return;
        try
        {
            if (Mutex.TryOpenExisting(AppMutex, out var other)) { other.Dispose(); return; }
            using var verified = Candidate.VerifiedFile(path);
            var setup = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Cache };
            foreach (var option in new[]{"/VERYSILENT","/SUPPRESSMSGBOXES","/NORESTART","/NOCLOSEAPPLICATIONS","/SP-","/UPDATE=1",
                "/DIR="+Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),"/LOG="+Path.Combine(Cache,"install.log")})
                setup.ArgumentList.Add(option);
            Process.Start(setup)?.Dispose();
        }
        catch (Exception ex) { Log(ex); }
    }
    void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Cache);
            File.WriteAllText(Path.Combine(Cache, "last-error.txt"), DateTime.UtcNow.ToString("O") + " " + ex.GetType().Name + " " + ex.Message);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
