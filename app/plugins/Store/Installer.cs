using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Store;

/// <summary>A release file; Url is its API address (application/octet-stream), which works with or without a token.</summary>
public sealed record GitHubAsset(string Name, string Url, long Size);

public sealed record GitHubRelease(string TagName, List<GitHubAsset> Assets);

public sealed record InstalledRelease(string Tag, string Asset);

/// <summary>
/// Installs a catalog title into its bundle (&lt;install folder&gt;/&lt;id&gt;, GameFolders: the folder the
/// player picks for a new install, else where the game already is):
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
        var game = DiscSpec.HoldsEntryXex(paths.Game);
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

    /// <summary>Downloads the port into the game's bundle, or a new one in <paramref name="folder"/> (else the default folder).</summary>
    public async Task<string> DownloadBuildAsync(CatalogTitle title, string? folder, JobProgress progress, CancellationToken cancel)
    {
        var paths = GameFolders.BundleOf(title.Id) is { } bundle ? new InstallPaths(bundle) : InstallPaths.In(folder ?? GameFolders.Default(), title.Id);
        var pattern = title.Assets.FirstOrDefault(a => a.Os == Catalog.CurrentOs)?.Name
            ?? throw new InvalidOperationException(StoreText.T.Format("install.noBuild", ("title", title.Title)));

        progress.Restart(StoreText.T["install.finding"], 0);
        var release = await LatestReleaseAsync(title.Repo, cancel);
        var asset = release.Assets.FirstOrDefault(a => Catalog.AssetMatches(pattern, a.Name))
            ?? throw new InvalidOperationException(StoreText.T.Format("install.noAsset", ("version", release.TagName), ("pattern", pattern)));

        Directory.CreateDirectory(paths.Bundle);
        CopyCachedArt(title.Id, paths);
        var zip = Path.Combine(paths.Bundle, "build.zip.download");
        progress.Restart(StoreText.T.Format("install.downloading", ("file", asset.Name)), asset.Size);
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

        progress.Restart(StoreText.T["install.extracting"], 0);
        var staging = paths.Build + ".new";
        DiscInstaller.DeleteDirectory(staging);
        try
        {
            ZipFile.ExtractToDirectory(zip, staging);
            // An archive holding one top folder: its content is the build.
            var entries = Directory.GetFileSystemEntries(staging);
            var root = entries.Length == 1 && Directory.Exists(entries[0]) ? entries[0] : staging;
            File.WriteAllBytes(Path.Combine(root, ".any360-release.json"), NetVueJson.SerializeToUtf8Bytes(new InstalledRelease(release.TagName, asset.Name)));
            DiscInstaller.Swap(root, paths.Build);
        }
        finally
        {
            DiscInstaller.DeleteDirectory(staging);
            File.Delete(zip);
        }

        if (Executable(title, paths) is not { } exe || !File.Exists(exe))
        {
            throw new InvalidOperationException($"L'archive {asset.Name} ne contient pas {title.Executable.FirstOrDefault(e => e.Os == Catalog.CurrentOs)?.Path}.");
        }

        WriteManifestIfReady(title);
        return StoreText.T.Format("install.done", ("title", title.Title), ("version", release.TagName));
    }

    public async Task<GitHubRelease> LatestReleaseAsync(string repo, CancellationToken cancel)
    {
        using var response = await _http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest", cancel);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException(StoreText.T.Format("install.noRelease", ("repo", repo)));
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

    /// <summary>
    /// Copies the player's disc into the game's bundle. With <paramref name="folder"/> other than the bundle's, the
    /// bundle (the port downloaded before) moves there first.
    /// </summary>
    public async Task<string> ActivateDiscAsync(CatalogTitle title, string source, string? folder, JobProgress progress, CancellationToken cancel)
    {
        var paths = InstallPaths.For(title.Id);
        if (folder is not null && !SameFolder(Path.GetDirectoryName(paths.Bundle), folder))
        {
            if (GameFolders.BundleOf(title.Id) is { } bundle)
            {
                if (GameFolders.Installed(Path.Combine(folder, title.Id)))
                {
                    throw new InvalidOperationException(StoreText.T.Format("move.taken", ("folder", folder)));
                }

                paths = new InstallPaths(await Task.Run(() => BundleMover.Move(bundle, folder, progress, StoreText.T.Format("move.moving", ("folder", folder)), cancel), cancel));
            }
            else
            {
                paths = InstallPaths.In(folder, title.Id);
            }
        }

        Directory.CreateDirectory(paths.Bundle);
        CopyCachedArt(title.Id, paths);
        var done = await DiscInstaller.ActivateAsync(title.Disc, source, paths.Game, paths.Bundle, progress, cancel);
        WriteManifestIfReady(title);
        return CoreText.T.Format("activated", ("title", DiscInstaller.Name(done.Title, title.Title)), ("files", done.Files), ("achievements", done.Achievements));
    }

    private static bool SameFolder(string? a, string b) =>
        a is not null && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>The catalog artwork the store cached in Any360's titles folder, into a bundle elsewhere that has none.</summary>
    private static void CopyCachedArt(string id, InstallPaths paths)
    {
        var cache = Path.Combine(LauncherPaths.TitlesRoot, id, "art");
        var art = Path.Combine(paths.Bundle, "art");
        if (!Directory.Exists(cache) || SameFolder(cache, art) || Directory.Exists(art))
        {
            return;
        }

        Directory.CreateDirectory(art);
        foreach (var file in Directory.GetFiles(cache))
        {
            File.Copy(file, Path.Combine(art, Path.GetFileName(file)));
        }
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
            ["disc"] = title.Disc,
            ["saves"] = title.Saves is { Length: > 0 } saves ? Catalog.Resolve(saves, paths) : null,
            ["achievementsTotal"] = 0,
            ["releaseState"] = title.State,
            ["dlc"] = title.Dlc is { Count: > 0 } dlc ? dlc : null,
            ["features"] = title.Features,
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

    /// <summary>True when the game's manifest is there but does not carry the catalog's release state, add-on packs, features, options or arguments yet.</summary>
    public static bool ManifestIsBehind(CatalogTitle title)
    {
        var paths = InstallPaths.For(title.Id);
        var file = paths.Manifest;
        try
        {
            return File.Exists(file)
                && NetVueJson.Deserialize<ManifestCatalogFields>(File.ReadAllText(file)) is { } written
                && (written.ReleaseState != title.State || !SameDlc(written.Dlc, title.Dlc)
                    || !(written.Features ?? ["*"]).SequenceEqual(title.Features ?? ["*"])
                    || !(written.Options ?? []).SequenceEqual(title.Options ?? [])
                    || !(written.Arguments ?? []).SequenceEqual((title.Arguments ?? []).Select(a => Catalog.Resolve(a, paths))));
        }
        catch
        {
            return false;
        }
    }

    private static bool SameDlc(List<DlcSpec>? written, List<DlcSpec>? catalog) =>
        (written ?? []).SequenceEqual(catalog ?? []);

    internal sealed record ManifestCatalogFields(
        string? ReleaseState = null, List<DlcSpec>? Dlc = null, List<string>? Features = null,
        List<ManifestOption>? Options = null, List<string>? Arguments = null);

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
}
