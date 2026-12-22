using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LauncherUpdate;

/// <summary>What the client shows: Options › Interface and the update notice.</summary>
/// <param name="Current">This launcher's version.</param>
/// <param name="Kind">How it is installed: installer, appimage, flatpak, deb, manual.</param>
/// <param name="Status">idle, checking, upToDate, available, downloading, installing, offline, error.</param>
/// <param name="Latest">The newest release's version, once known.</param>
/// <param name="ReleaseUrl">Its release page.</param>
/// <param name="Asset">The package this install updates from (named in the signed SHA256SUMS).</param>
/// <param name="Command">Flatpak / .deb: the command that installs the downloaded package.</param>
/// <param name="Progress">Download progress, 0–100.</param>
/// <param name="Error">Why the last step failed: network, http, signature, manifest, noAsset, hash, gameRunning, notWritable, download, notAvailable.</param>
/// <param name="CheckedAt">When the releases were last checked (ISO 8601).</param>
/// <param name="AutoCheck">The option: check at start-up.</param>
/// <param name="CanInstall">The launcher can install it by itself (Windows installer, AppImage).</param>
public sealed record UpdateState(
    string Current,
    string Kind,
    string Status,
    string? Latest,
    string? ReleaseUrl,
    string? Asset,
    string? Command,
    int Progress,
    string? Error,
    string? CheckedAt,
    bool AutoCheck,
    bool CanInstall);

/// <summary>The last check, kept between sessions (launcher-update.json): start-up checks are throttled with it.</summary>
public sealed record UpdateCheckFile(string? CheckedAt, string? Latest);

/// <summary>
/// Everything the updater takes from the machine, so tests can stand in for it:
/// environment, files, network, processes, the clock, leaving the app.
/// </summary>
public sealed class UpdateSystem
{
    public string Os { get; init; } = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "other";
    public Version Current { get; init; } = LauncherVersion.Current;
    public string DataRoot { get; init; } = LauncherPaths.DataRoot;
    public Func<string, string?> Variable { get; init; } = Environment.GetEnvironmentVariable;
    public Func<string?> ProcessPath { get; init; } = () => Environment.ProcessPath;
    public Func<string, bool> FileExists { get; init; } = File.Exists;
    public Func<bool> NetworkAvailable { get; init; } = NetworkInterface.GetIsNetworkAvailable;
    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;
    public HttpMessageHandler? Handler { get; init; }

    /// <summary>The key releases must be signed with: always <see cref="ReleaseKey"/>, except in tests.</summary>
    public OpenPgp.PublicKey Key { get; init; } = ReleaseKey.Key;

    /// <summary>Starts the installer or the new AppImage.</summary>
    public Action<ProcessStartInfo> Start { get; init; } = info => Process.Start(info)?.Dispose();

    /// <summary>
    /// Leaves the launcher so the installer can replace it: shortly after, so the
    /// HTTP answer that started the install still reaches the client.
    /// </summary>
    public Action Exit { get; init; } = () => _ = Task.Run(async () =>
    {
        await Task.Delay(800).ConfigureAwait(false);
        Environment.Exit(0);
    });
}

/// <summary>
/// The launcher updating itself from its GitHub releases.
///
/// <para><b>Check</b>: github.com/&lt;repo&gt;/releases/latest answers a redirect
/// to the newest release's tag (no call to api.github.com, so no 60-per-hour
/// limit). If it is newer, its <c>SHA256SUMS</c> and <c>SHA256SUMS.asc</c>
/// are downloaded and the signature checked with the release key compiled in
/// here (<see cref="ReleaseKey"/>), never with a key from the release. The
/// signed list then names the package and its hash. At start-up the check
/// runs only if the option allows it, the network is up, and the last one
/// (found nothing new) is more than <see cref="AutoCheckInterval"/> old.</para>
///
/// <para><b>Install</b>, by how the launcher was installed: Windows (NSIS) —
/// download the installer, check its SHA-256, run it with /P /UPDATE /R
/// (progress only, no questions, restart: what Tauri's own updater passes) and
/// quit; AppImage — download next to $APPIMAGE, check, replace the file,
/// start it and quit; Flatpak and .deb — only the release page and the
/// command, the system's package manager installs it. Never while a game runs.</para>
/// </summary>
public sealed class LauncherUpdater
{
    public const string Repository = "GaetanVigner/Any360Launcher";
    public const string AutoCheckOption = "launcherUpdateCheck";
    public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(6);
    private const long MaxDownload = 1L << 30;

    private readonly UpdateSystem _system;
    private readonly HttpClient _http;
    private readonly InstallKind _kind;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _checking = new(1, 1);
    private UpdateState _state;
    private ReleaseManifest? _manifest;
    private string? _tag;

    public LauncherUpdater(UpdateSystem? system = null)
    {
        _system = system ?? new UpdateSystem();
        _kind = Probe(_system);
        _http = new HttpClient(_system.Handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Any360Launcher", _system.Current.ToString(3)));
        _state = new UpdateState(_system.Current.ToString(3), KindName(_kind), "idle", null, null, null, null, 0, null, ReadFile().CheckedAt, true, CanInstall(_kind));
        ClearDownloads();
    }

    /// <summary>Installers left by an earlier update (it has run by now).</summary>
    private void ClearDownloads()
    {
        var folder = Path.Combine(_system.DataRoot, "updates");
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    TryDelete(file);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public InstallKind Kind => _kind;

    /// <summary>The state, with the option as it is now.</summary>
    public UpdateState State(bool autoCheck)
    {
        lock (_lock)
        {
            return _state = _state with { AutoCheck = autoCheck };
        }
    }

    /// <summary>How this copy was installed, from where it runs.</summary>
    public static InstallKind Probe(UpdateSystem system)
    {
        switch (system.Os)
        {
            case "windows":
                // The release's NSIS installer puts its uninstaller beside the launcher.
                var exe = system.ProcessPath();
                return exe is not null && Path.GetDirectoryName(exe) is { } folder && system.FileExists(Path.Combine(folder, "uninstall.exe"))
                    ? InstallKind.WindowsInstaller
                    : InstallKind.Manual;
            case "linux":
                if (system.Variable("FLATPAK_ID") is { Length: > 0 } || system.FileExists("/.flatpak-info"))
                {
                    return InstallKind.Flatpak;
                }

                if (system.Variable("APPIMAGE") is { Length: > 0 } appImage && system.FileExists(appImage))
                {
                    return InstallKind.AppImage;
                }

                return system.ProcessPath() is { } path && path.StartsWith("/usr/", StringComparison.Ordinal) ? InstallKind.Deb : InstallKind.Manual;
            default:
                return InstallKind.Manual;
        }
    }

    public static bool CanInstall(InstallKind kind) => kind is InstallKind.WindowsInstaller or InstallKind.AppImage;

    public static string KindName(InstallKind kind) => kind switch
    {
        InstallKind.WindowsInstaller => "installer",
        InstallKind.AppImage => "appimage",
        InstallKind.Flatpak => "flatpak",
        InstallKind.Deb => "deb",
        _ => "manual",
    };

    /// <summary>
    /// Looks for a newer release. <paramref name="auto"/>: the start-up check —
    /// skipped when the option is off, and throttled (see the class).
    /// </summary>
    public async Task<UpdateState> CheckAsync(bool auto, bool autoCheck)
    {
        if (auto)
        {
            if (!autoCheck)
            {
                return State(autoCheck);
            }

            var last = ReadFile();
            if (DateTimeOffset.TryParse(last.CheckedAt, out var at) && _system.Now() - at < AutoCheckInterval
                && (ReleaseManifest.ParseTag(last.Latest) is not { } known || known <= _system.Current))
            {
                return Set(s => s with { Status = "upToDate", Latest = last.Latest ?? s.Latest, Error = null }, autoCheck);
            }
        }

        if (!await _checking.WaitAsync(0).ConfigureAwait(false))
        {
            return State(autoCheck);
        }

        try
        {
            lock (_lock)
            {
                if (_state.Status is "downloading" or "installing")
                {
                    return _state;
                }
            }

            Set(s => s with { Status = "checking", Error = null }, autoCheck);
            if (!_system.NetworkAvailable())
            {
                return Set(s => s with { Status = "offline" }, autoCheck);
            }

            return Set(await FetchAsync().ConfigureAwait(false), autoCheck);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            Console.Error.WriteLine($"[update] check: {e.Message}");
            return Set(s => s with { Status = "offline", Error = "network" }, autoCheck);
        }
        finally
        {
            _checking.Release();
        }
    }

    private async Task<Func<UpdateState, UpdateState>> FetchAsync()
    {
        using var latest = await SendAsync($"https://github.com/{Repository}/releases/latest", follow: false).ConfigureAwait(false);
        var location = latest.Headers.Location?.ToString() ?? "";
        var tag = location.Contains("/releases/tag/", StringComparison.Ordinal) ? Uri.UnescapeDataString(location[(location.LastIndexOf('/') + 1)..]) : null;
        if (ReleaseManifest.ParseTag(tag) is not { } version)
        {
            Console.Error.WriteLine($"[update] releases/latest: HTTP {(int)latest.StatusCode} {location}");
            return Failed("http");
        }

        var now = _system.Now().ToString("O");
        WriteFile(new UpdateCheckFile(now, tag));
        if (version <= _system.Current)
        {
            return s => s with { Status = "upToDate", Latest = version.ToString(3), CheckedAt = now, Error = null };
        }

        var sums = await DownloadSmallAsync($"https://github.com/{Repository}/releases/download/{tag}/SHA256SUMS").ConfigureAwait(false);
        var signature = await DownloadSmallAsync($"https://github.com/{Repository}/releases/download/{tag}/SHA256SUMS.asc").ConfigureAwait(false);
        if (sums is null || signature is null)
        {
            return Failed("http");
        }

        if (!OpenPgp.VerifyDetached(sums, Encoding.ASCII.GetString(signature), _system.Key))
        {
            Console.Error.WriteLine($"[update] {tag}: SHA256SUMS.asc does not verify with key {_system.Key.Fingerprint}");
            return Failed("signature");
        }

        var manifest = ReleaseManifest.Parse(Encoding.UTF8.GetString(sums));
        if (manifest.ReleaseVersion() != version)
        {
            // A signed list from another release (an old one replayed under a new tag): refused.
            return Failed("manifest");
        }

        var asset = manifest.AssetFor(_kind);
        lock (_lock)
        {
            _manifest = manifest;
            _tag = tag;
        }

        var command = asset is null ? null : _kind switch
        {
            InstallKind.Flatpak => $"flatpak install --user {asset.Value.Name}",
            InstallKind.Deb => $"sudo apt install ./{asset.Value.Name}",
            _ => null,
        };

        return s => s with
        {
            Status = "available",
            Latest = version.ToString(3),
            ReleaseUrl = $"https://github.com/{Repository}/releases/tag/{tag}",
            Asset = asset?.Name,
            Command = command,
            CheckedAt = now,
            Error = CanInstall(_kind) && asset is null ? "noAsset" : null,
            CanInstall = CanInstall(_kind) && asset is not null,
        };
    }

    private static Func<UpdateState, UpdateState> Failed(string error) => s => s with { Status = "error", Error = error, CanInstall = false };

    /// <summary>
    /// Downloads, checks and installs the update found by the last check, in
    /// the background (the state follows it). Refused while a game runs.
    /// </summary>
    public UpdateState Install(bool gameRunning, bool autoCheck)
    {
        ReleaseManifest? manifest;
        string? tag;
        lock (_lock)
        {
            if (_state.Status is "downloading" or "installing")
            {
                return _state;
            }

            manifest = _state.Status == "available" ? _manifest : null;
            tag = _tag;
        }

        if ( manifest is null || tag is null || !CanInstall(_kind) || manifest.AssetFor(_kind) is not { } asset)
        {
            return Set(s => s with { Error = "notAvailable" }, autoCheck);
        }

        if (gameRunning)
        {
            return Set(s => s with { Error = "gameRunning" }, autoCheck);
        }

        var started = Set(s => s with { Status = "downloading", Progress = 0, Error = null }, autoCheck);
        _ = Task.Run(() => InstallAsync(tag, asset.Name, asset.Sha256, autoCheck));
        return started;
    }

    private async Task InstallAsync(string tag, string name, string sha256, bool autoCheck)
    {
        string? file = null;
        try
        {
            file = _kind == InstallKind.AppImage
                ? Path.Combine(Path.GetDirectoryName(_system.Variable("APPIMAGE")!)!, $".{name}.update")
                : Path.Combine(_system.DataRoot, "updates", name);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await using (File.Create(file))
                {
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                Console.Error.WriteLine($"[update] {file}: {e.Message}");
                Set(s => s with { Status = "available", Error = "notWritable", CanInstall = false }, autoCheck);
                return;
            }

            var hash = await DownloadAsync($"https://github.com/{Repository}/releases/download/{tag}/{name}", file, autoCheck).ConfigureAwait(false);
            if (hash is null)
            {
                Set(s => s with { Status = "available", Error = "download" }, autoCheck);
                TryDelete(file);
                return;
            }

            if (!string.Equals(hash, sha256, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"[update] {name}: SHA-256 {hash}, signed list says {sha256}");
                Set(s => s with { Status = "available", Error = "hash" }, autoCheck);
                TryDelete(file);
                return;
            }

            Set(s => s with { Status = "installing", Progress = 100 }, autoCheck);
            if (_kind == InstallKind.WindowsInstaller)
            {
                // Shell execute: the installer may ask for elevation (a per-machine install).
                _system.Start(new ProcessStartInfo(file) { UseShellExecute = true, Arguments = "/P /UPDATE /R" });
            }
            else
            {
                var target = _system.Variable("APPIMAGE")!;
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                }

                File.Move(file, target, overwrite: true);
                var start = new ProcessStartInfo(target) { UseShellExecute = false };
                CleanAppImageEnvironment(start.Environment, _system.Variable("APPDIR"));
                _system.Start(start);
            }

            _system.Exit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[update] install: {e}");
            Set(s => s with { Status = "available", Error = e is HttpRequestException or TaskCanceledException ? "network" : "download" }, autoCheck);
            if (file is not null && _kind == InstallKind.AppImage)
            {
                TryDelete(file);
            }
        }
    }

    /// <summary>
    /// The environment the new AppImage starts with: without the running one's
    /// variables (APPIMAGE, APPDIR, ARGV0, OWD) and without the paths into its
    /// mount, which disappears when this process quits.
    /// </summary>
    public static void CleanAppImageEnvironment(IDictionary<string, string?> environment, string? appDir)
    {
        foreach (var name in new[] { "APPIMAGE", "APPDIR", "ARGV0", "OWD" })
        {
            environment.Remove(name);
        }

        if (string.IsNullOrEmpty(appDir))
        {
            return;
        }

        foreach (var name in environment.Keys.ToList())
        {
            var value = environment[name];
            if (value is null || !value.Contains(appDir, StringComparison.Ordinal))
            {
                continue;
            }

            var kept = value.Split(':').Where(p => !p.StartsWith(appDir, StringComparison.Ordinal)).ToArray();
            if (kept.Length == 0 || kept.All(string.IsNullOrEmpty) || kept.Any(p => p.Contains(appDir, StringComparison.Ordinal)))
            {
                environment.Remove(name);
            }
            else
            {
                environment[name] = string.Join(':', kept);
            }
        }
    }

    /// <summary>Streams a release file to <paramref name="file"/>; its SHA-256, or null if the download failed.</summary>
    private async Task<string?> DownloadAsync(string url, string file, bool autoCheck)
    {
        using var response = await SendAsync(url, follow: true).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            Console.Error.WriteLine($"[update] {url}: HTTP {(int)response.StatusCode}");
            return null;
        }

        var total = response.Content.Headers.ContentLength;
        if (total > MaxDownload)
        {
            return null;
        }

        await using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        await using var output = File.Create(file);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long done = 0;
        var shown = -1;
        int read;
        while ((read = await input.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            done += read;
            if (done > MaxDownload)
            {
                return null;
            }

            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            var percent = total is > 0 ? (int)(done * 100 / total.Value) : 0;
            if (percent != shown)
            {
                shown = percent;
                Set(s => s with { Progress = Math.Min(percent, 99) }, autoCheck);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private async Task<byte[]?> DownloadSmallAsync(string url)
    {
        using var response = await SendAsync(url, follow: true).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 1 << 20)
        {
            Console.Error.WriteLine($"[update] {url}: HTTP {(int)response.StatusCode}");
            return null;
        }

        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }

    /// <summary>A GET; redirects followed by hand (https only, at most 5) so the latest-release redirect can be read as is.</summary>
    private async Task<HttpResponseMessage> SendAsync(string url, bool follow)
    {
        var uri = new Uri(url);
        for (var hop = 0; ; hop++)
        {
            var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            var redirect = response.StatusCode is HttpStatusCode.Moved or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
            if (!follow || !redirect || hop >= 5 || response.Headers.Location is not { } location)
            {
                return response;
            }

            var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
            response.Dispose();
            if (next.Scheme != Uri.UriSchemeHttps)
            {
                throw new HttpRequestException($"redirect to {next.Scheme}");
            }

            uri = next;
        }
    }

    private UpdateState Set(Func<UpdateState, UpdateState> change, bool autoCheck)
    {
        lock (_lock)
        {
            return _state = change(_state) with { AutoCheck = autoCheck };
        }
    }

    private string CheckFile => Path.Combine(_system.DataRoot, "launcher-update.json");

    private UpdateCheckFile ReadFile()
    {
        try
        {
            if (File.Exists(CheckFile))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(CheckFile));
                var root = document.RootElement;
                return new UpdateCheckFile(
                    root.TryGetProperty("checkedAt", out var c) ? c.GetString() : null,
                    root.TryGetProperty("latest", out var l) ? l.GetString() : null);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            Console.Error.WriteLine($"[update] {CheckFile}: {e.Message}");
        }

        return new UpdateCheckFile(null, null);
    }

    private void WriteFile(UpdateCheckFile file)
    {
        try
        {
            Directory.CreateDirectory(_system.DataRoot);
            using var stream = File.Create(CheckFile);
            using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
            writer.WriteStartObject();
            writer.WriteString("checkedAt", file.CheckedAt);
            writer.WriteString("latest", file.Latest);
            writer.WriteEndObject();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[update] {CheckFile}: {e.Message}");
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
