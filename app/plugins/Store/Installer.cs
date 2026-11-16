using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Store;

/// <summary>A release file; Url is its API address (application/octet-stream), which works with or without a token.</summary>
public sealed record GitHubAsset(string Name, string Url, long Size);

public sealed record GitHubRelease(string TagName, List<GitHubAsset> Assets);

public sealed record InstalledRelease(string Tag, string Asset);

/// <summary>
/// Installs a catalog title into its bundle (LauncherPaths.TitlesRoot/&lt;id&gt;):
///
///   1. the port: the latest GitHub release asset for this OS, unzipped into build/;
///   2. the game: the player's disc (an .iso or the extracted folder), checked
///      against the catalog's default.xex (size + SHA-256), every file but the
///      excluded prefixes copied into game/ (staging folder, size check, swap:
///      a failed or cancelled copy leaves the previous files as they were), then
///      its name, icon and achievements read from the XEX (title.json…);
///   3. any360.game.json, which makes it a game of the library.
///
/// Every step can be redone; the manifest is written as soon as both parts are
/// there.
/// </summary>
public sealed class Installer(HttpMessageHandler? handler = null)
{
    private const long SpaceMargin = 64L << 20;


    private readonly HttpClient _http = CreateClient(handler);

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var http = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null) { Timeout = Timeout.InfiniteTimeSpan };
        GitHubAuth.Apply(http);
        return http;
    }

    // ---- state ----------------------------------------------------------------------

    public static string State(CatalogTitle title)
    {
        var paths = InstallPaths.For(title.Id);
        var build = Executable(title, paths) is { } exe && File.Exists(exe);
        var game = File.Exists(Path.Combine(paths.Game, "default.xex"));
        return (build, game) switch
        {
            (true, true) => "installed",
            (true, false) => "needs-disc",
            (false, true) => "needs-build",
            _ => "available",
        };
    }

    public static string? Executable(CatalogTitle title, InstallPaths paths) =>
        title.Executable.FirstOrDefault(e => e.Os == Catalog.CurrentOs) is { } exe ? Path.Combine(paths.Build, exe.Path) : null;

    // ---- 1. the port --------------------------------------------------------------

    public async Task<string> DownloadBuildAsync(CatalogTitle title, JobProgress progress, CancellationToken cancel)
    {
        var paths = InstallPaths.For(title.Id);
        var pattern = title.Assets.FirstOrDefault(a => a.Os == Catalog.CurrentOs)?.Name
            ?? throw new InvalidOperationException($"{title.Title} n'a pas de build pour ce système.");

        progress.Restart("Recherche de la dernière version", 0);
        var release = await LatestReleaseAsync(title.Repo, cancel);
        var asset = release.Assets.FirstOrDefault(a => Catalog.AssetMatches(pattern, a.Name))
            ?? throw new InvalidOperationException($"La dernière version ({release.TagName}) ne contient pas de fichier « {pattern} ».");

        Directory.CreateDirectory(paths.Bundle);
        var zip = Path.Combine(paths.Bundle, "build.zip.download");
        progress.Restart($"Téléchargement de {asset.Name}", asset.Size);
        using var download = new HttpRequestMessage(HttpMethod.Get, asset.Url);
        download.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
        using (var response = await _http.SendAsync(download, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(cancel);
            await using var file = File.Create(zip);
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await body.ReadAsync(buffer, cancel)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                progress.Add(read);
            }
        }

        progress.Restart("Décompression", 0);
        var staging = paths.Build + ".new";
        DeleteDirectory(staging);
        try
        {
            ZipFile.ExtractToDirectory(zip, staging);
            // An archive holding one top folder: its content is the build.
            var entries = Directory.GetFileSystemEntries(staging);
            var root = entries.Length == 1 && Directory.Exists(entries[0]) ? entries[0] : staging;
            File.WriteAllBytes(Path.Combine(root, ".any360-release.json"), NetVueJson.SerializeToUtf8Bytes(new InstalledRelease(release.TagName, asset.Name)));
            Swap(root, paths.Build);
        }
        finally
        {
            DeleteDirectory(staging);
            File.Delete(zip);
        }

        if (Executable(title, paths) is not { } exe || !File.Exists(exe))
        {
            throw new InvalidOperationException($"L'archive {asset.Name} ne contient pas {title.Executable.FirstOrDefault(e => e.Os == Catalog.CurrentOs)?.Path}.");
        }

        WriteManifestIfReady(title);
        return $"{title.Title} {release.TagName} téléchargé.";
    }

    public async Task<GitHubRelease> LatestReleaseAsync(string repo, CancellationToken cancel)
    {
        using var response = await _http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest", cancel);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"{repo} n'a publié aucune version.");
        }

        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
        var root = json.RootElement;
        var assets = root.GetProperty("assets").EnumerateArray()
            .Select(a => new GitHubAsset(a.GetProperty("name").GetString() ?? "", a.GetProperty("url").GetString() ?? "", a.GetProperty("size").GetInt64()))
            .ToList();
        return new GitHubRelease(root.GetProperty("tag_name").GetString() ?? "?", assets);
    }

    // ---- 2. the game ----------------------------------------------------------------

    /// <summary>The source's files: an XDVDFS image, or a folder holding default.xex.</summary>
    private sealed class DiscSource : IDisposable
    {
        private readonly XdvdfsImage? _image;
        private readonly string? _folder;

        public List<(string Path, long Size)> Files { get; }

        public DiscSource(string path)
        {
            if (Directory.Exists(path))
            {
                _folder = path;
                Files = [.. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Select(f => (Path.GetRelativePath(path, f).Replace('\\', '/'), new FileInfo(f).Length))];
            }
            else if (File.Exists(path))
            {
                try
                {
                    _image = XdvdfsImage.Open(path);
                }
                catch (XdvdfsException e) when (e.Status == XdvdfsStatus.NotAnImage)
                {
                    throw new InvalidOperationException("Ce fichier n'est pas une image de disque Xbox 360.");
                }

                Files = [.. _image.Files.Select(f => (f.Path, f.Size))];
            }
            else
            {
                throw new InvalidOperationException("Ce fichier ou dossier n'existe pas.");
            }
        }

        public void CopyTo(string relative, Stream destination, Action<long> progress, CancellationToken cancel)
        {
            if (_image is not null)
            {
                _image.CopyTo(_image.Find(relative)!, destination, progress, cancel);
                return;
            }

            using var source = File.OpenRead(Path.Combine(_folder!, relative));
            var buffer = new byte[1 << 20];
            int read;
            while ((read = source.Read(buffer)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                destination.Write(buffer, 0, read);
                progress(read);
            }
        }

        public void Dispose() => _image?.Dispose();
    }

    public Task<string> ActivateDiscAsync(CatalogTitle title, string source, JobProgress progress, CancellationToken cancel) =>
        Task.Run(() => ActivateDisc(title, source, progress, cancel), cancel);

    private string ActivateDisc(CatalogTitle title, string source, JobProgress progress, CancellationToken cancel)
    {
        var paths = InstallPaths.For(title.Id);
        progress.Restart("Lecture du disque", 0);
        using var disc = new DiscSource(source);

        var xex = disc.Files.FirstOrDefault(f => string.Equals(f.Path, "default.xex", StringComparison.OrdinalIgnoreCase));
        if (xex.Path is null)
        {
            throw new InvalidOperationException("Pas de default.xex à la racine : ce n'est pas un disque de jeu Xbox 360.");
        }

        progress.Restart("Vérification de la version du jeu", xex.Size);
        string sha;
        using (var hasher = new HashingStream())
        {
            disc.CopyTo(xex.Path, hasher, progress.Add, cancel);
            sha = hasher.Hex();
        }

        if (xex.Size != title.Disc.XexSize || !string.Equals(sha, title.Disc.XexSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Ce disque n'est pas la version de {title.Title} que ce portage prend en charge (default.xex différent).");
        }

        var excluded = title.Disc.Excluded ?? ["$SystemUpdate/"];
        var files = disc.Files.Where(f => !excluded.Any(p => f.Path.StartsWith(p, StringComparison.OrdinalIgnoreCase))).ToList();
        var total = files.Sum(f => f.Size);
        Directory.CreateDirectory(paths.Bundle);
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(paths.Bundle))!).AvailableFreeSpace;
        if (free < total + SpaceMargin)
        {
            throw new InvalidOperationException($"Espace disque insuffisant : {total / (1 << 30):0.0} Go nécessaires, {free / (1 << 30):0.0} Go libres.");
        }

        var staging = paths.Game + ".new";
        DeleteDirectory(staging);
        try
        {
            progress.Restart("Copie des fichiers du jeu", total);
            foreach (var (relative, size) in files)
            {
                cancel.ThrowIfCancellationRequested();
                var target = Path.GetFullPath(Path.Combine(staging, relative));
                if (!target.StartsWith(Path.GetFullPath(staging) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Chemin dangereux dans le disque : {relative}");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using (var output = File.Create(target))
                {
                    disc.CopyTo(relative, output, progress.Add, cancel);
                }

                if (new FileInfo(target).Length != size)
                {
                    throw new InvalidOperationException($"Copie incomplète : {relative}");
                }
            }

            progress.Restart("Finalisation", 0);
            Swap(staging, paths.Game);
        }
        finally
        {
            DeleteDirectory(staging);
        }

        progress.Restart("Lecture des succès du jeu", 0);
        var (info, achievements) = SpaExtractor.Extract(Path.Combine(paths.Game, "default.xex"), paths.Bundle);
        WriteManifestIfReady(title);
        return $"{info.Names.GetValueOrDefault(info.DefaultLanguage) ?? title.Title} activé : {files.Count} fichiers, {achievements} succès.";
    }

    // ---- 3. the manifest ------------------------------------------------------------

    /// <summary>Writes any360.game.json once the build and the game are both there; true when written.</summary>
    public static bool WriteManifestIfReady(CatalogTitle title)
    {
        var paths = InstallPaths.For(title.Id);
        if (State(title) != "installed")
        {
            return false;
        }

        Directory.CreateDirectory(paths.UserData);
        var manifest = new Dictionary<string, object?>
        {
            ["id"] = title.Id,
            ["title"] = title.Title,
            ["repo"] = title.Repo,
            ["titleId"] = title.TitleId,
            ["version"] = ReadRelease(paths)?.Tag,
            ["executable"] = title.Executable.ToDictionary(e => e.Os, e => "build/" + e.Path.Replace('\\', '/')),
            ["arguments"] = (title.Arguments ?? []).Select(a => Catalog.Resolve(a, paths)).ToList(),
            ["options"] = title.Options,
            ["userData"] = "user_data",
            ["saves"] = title.Saves is { Length: > 0 } saves ? Catalog.Resolve(saves, paths) : null,
            ["achievementsTotal"] = 0,
        };

        // What the metadata step read from the disc wins over the catalog.
        var titleFile = Path.Combine(paths.Bundle, "title.json");
        if (File.Exists(titleFile) && NetVueJson.Deserialize<TitleFile>(File.ReadAllText(titleFile)) is { } info)
        {
            manifest["titleId"] = info.TitleId;
        }

        var achievementsFile = Path.Combine(paths.Bundle, "achievements.json");
        if (File.Exists(achievementsFile))
        {
            manifest["achievementsTotal"] = NetVueJson.Deserialize<List<AchievementFile>>(File.ReadAllText(achievementsFile))?.Count ?? 0;
        }

        // Artwork the player or Any360's tools added stays.
        foreach (var (key, file) in new[] { ("cover", "art/cover.jpg"), ("hero", "art/hero.jpg") })
        {
            if (File.Exists(Path.Combine(paths.Bundle, file)))
            {
                manifest[key] = file;
            }
        }

        File.WriteAllBytes(paths.Manifest + ".tmp", NetVueJson.SerializeToUtf8Bytes(manifest));
        File.Move(paths.Manifest + ".tmp", paths.Manifest, overwrite: true);
        return true;
    }

    public static InstalledRelease? ReadRelease(InstallPaths paths)
    {
        var file = Path.Combine(paths.Build, ".any360-release.json");
        try
        {
            return File.Exists(file) ? NetVueJson.Deserialize<InstalledRelease>(File.ReadAllText(file)) : null;
        }
        catch
        {
            return null;
        }
    }

    // ---- files ----------------------------------------------------------------------

    /// <summary>Puts a staged folder in place, the previous one kept until the new one is there.</summary>
    private static void Swap(string staged, string target)
    {
        var backup = target + ".old";
        DeleteDirectory(backup);
        if (Directory.Exists(target))
        {
            Directory.Move(target, backup);
        }

        try
        {
            Directory.Move(staged, target);
        }
        catch
        {
            if (Directory.Exists(backup) && !Directory.Exists(target))
            {
                Directory.Move(backup, target);
            }

            throw;
        }

        DeleteDirectory(backup);
    }

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>A write-only stream that hashes what it is given.</summary>
    private sealed class HashingStream : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public string Hex() => Convert.ToHexString(_hash.GetHashAndReset());

        public override void Write(byte[] buffer, int offset, int count) => _hash.AppendData(buffer, offset, count);

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position { get; set; }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}
