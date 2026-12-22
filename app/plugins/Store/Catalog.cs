using System.Text.RegularExpressions;

namespace Store;

/// <summary>
/// The catalog of Any360 ports: GaetanVigner/Any360Catalog's catalog.json.
/// Only what is needed to install and start a port, nothing of the game:
///
/// <code>
/// { "version": 1, "titles": [ {
///     "id": "crackdown", "title": "Crackdown", "titleId": "4D5307DC",
///     "repo": "GaetanVigner/CrackdownRewrite", "description": "…",
///     "disc": { "xexSha256": "7AAA…", "xexSize": 14270464, "excluded": ["$SystemUpdate/"] },
///     "assets": [ { "os": "windows", "name": "Crackdown-*-windows-x64.zip" } ],
///     "executable": [ { "os": "windows", "path": "crackdown.exe" } ],
///     "arguments": ["--game_data_root={game}", "--user_data_root={userData}"],
///     "options": [ { "key": "fpsLimit", "argument": "--crackdown_frame_rate={value}",
///                    "values": { "0": ["--any360_gpu_vblank_hz=1000"] } } ],
///     "saves": "{userData}",
///     "cover": "art/crackdown/cover.jpg", "hero": "art/crackdown/hero.jpg",
///     "glyphs": true, "state": "beta",
///     "dlc": [ { "contentId": "E4DDBC10…", "name": "Four-Play Pack" },
///              { "contentId": "AA10729E…", "name": "Free-For-All Pack", "requiresTitleUpdate": true } ],
///     "features": ["fpsOverlay", "fsr"]
/// } ] }
/// </code>
///
/// Placeholders: {game} the disc files, {userData} the port's user data,
/// {build} the downloaded build — all in the title's bundle
/// (&lt;install folder&gt;/&lt;id&gt;, see GameFolders).
///
/// "glyphs" (the port draws its prompts with Any360's input glyphs) and "state"
/// (alpha, beta or release: how far the port is) are optional, so a catalog
/// written before them still loads. So is "dlc": the title's known add-on
/// packs (content ID, name, and whether the pack needs a title update the port
/// does not run), copied into the game's manifest for the Content module.
/// So is "features": the launcher features the title's current release
/// supports (GameFeatures), copied into its manifest; names this launcher does
/// not know are kept and ignored, absent means every feature.
/// </summary>
public sealed record CatalogFile(int Version, List<CatalogTitle> Titles);

public sealed record CatalogTitle(
    string Id,
    string Title,
    string? TitleId,
    string Repo,
    string? Description,
    DiscSpec Disc,
    List<CatalogAsset> Assets,
    List<CatalogExecutable> Executable,
    List<string>? Arguments,
    List<ManifestOption>? Options,
    string? Saves,
    string? Cover = null,
    string? Hero = null,
    bool? Glyphs = null,
    string? State = null,
    List<DlcSpec>? Dlc = null,
    List<string>? Features = null);


public sealed record CatalogAsset(string Os, string Name);

public sealed record CatalogExecutable(string Os, string Path);

public static partial class Catalog
{
    public const string DefaultUrl = "https://raw.githubusercontent.com/GaetanVigner/Any360Catalog/main/catalog.json";
    public static readonly string[] Placeholders = ["{game}", "{userData}", "{build}"];

    /// <summary>A port's "state", least to most finished.</summary>
    public static readonly string[] ReleaseStates = ["alpha", "beta", "release"];

    public static string CurrentOs =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,40}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[0-9A-Fa-f]{64}$")]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex("^[0-9A-F]{40}$")]
    private static partial Regex ContentIdPattern();

    [GeneratedRegex("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepoPattern();

    [GeneratedRegex(@"^(https://|art/)(?!.*\.\.)\S*\.(jpg|jpeg|png|webp)$", RegexOptions.IgnoreCase)]
    private static partial Regex ArtPattern();

    /// <summary>Every problem of a catalog, empty when it is valid.</summary>
    public static List<string> Validate(CatalogFile catalog)
    {
        var errors = new List<string>();
        if (catalog.Version != 1)
        {
            errors.Add($"version {catalog.Version}: this launcher reads version 1");
        }

        var ids = new HashSet<string>();
        foreach (var t in catalog.Titles ?? [])
        {
            var at = $"'{t.Id}'";
            if (t.Id is null || !IdPattern().IsMatch(t.Id))
            {
                errors.Add($"{at}: id must be lowercase letters, digits and dashes");
            }
            else if (!ids.Add(t.Id))
            {
                errors.Add($"{at}: id listed twice");
            }

            if (string.IsNullOrWhiteSpace(t.Title))
            {
                errors.Add($"{at}: no title");
            }

            if (t.Repo is null || !RepoPattern().IsMatch(t.Repo))
            {
                errors.Add($"{at}: repo must be owner/name");
            }

            if (t.Disc is null || t.Disc.XexSha256 is null || !Sha256Pattern().IsMatch(t.Disc.XexSha256) || t.Disc.XexSize <= 0)
            {
                errors.Add($"{at}: disc needs xexSha256 (64 hex digits) and xexSize");
            }

            if (t.Assets is not { Count: > 0 })
            {
                errors.Add($"{at}: no release asset");
            }

            foreach (var asset in t.Assets ?? [])
            {
                if ((t.Executable ?? []).All(e => e.Os != asset.Os))
                {
                    errors.Add($"{at}: no executable for {asset.Os}");
                }
            }

            var contentIds = new HashSet<string>();
            foreach (var dlc in t.Dlc ?? [])
            {
                if (dlc?.ContentId is null || !ContentIdPattern().IsMatch(dlc.ContentId))
                {
                    errors.Add($"{at}: dlc contentId must be 40 upper-case hex digits");
                }
                else if (!contentIds.Add(dlc.ContentId))
                {
                    errors.Add($"{at}: dlc {dlc.ContentId} listed twice");
                }

                if (string.IsNullOrWhiteSpace(dlc?.Name))
                {
                    errors.Add($"{at}: dlc {dlc?.ContentId} has no name");
                }
            }

            var keys = new HashSet<string>();
            foreach (var option in t.Options ?? [])
            {
                if (string.IsNullOrWhiteSpace(option?.Key))
                {
                    errors.Add($"{at}: an option has no key");
                    continue;
                }

                if (!keys.Add(option.Key))
                {
                    errors.Add($"{at}: option {option.Key} listed twice");
                }

                if (option.Argument is null || (option.Argument.Length == 0 && option.Values is not { Count: > 0 }))
                {
                    errors.Add($"{at}: option {option.Key} needs an argument or values");
                }

                foreach (var (value, arguments) in option.Values ?? [])
                {
                    if (arguments is not { Count: > 0 } || arguments.Any(string.IsNullOrWhiteSpace))
                    {
                        errors.Add($"{at}: option {option.Key} value '{value}' needs arguments");
                    }
                }
            }

            if (t.State is not null && !ReleaseStates.Contains(t.State))
            {
                errors.Add($"{at}: state must be alpha, beta or release, not '{t.State}'");
            }

            foreach (var (kind, value) in new[] { ("cover", t.Cover), ("hero", t.Hero) })
            {
                if (value is not null && !ArtPattern().IsMatch(value))
                {
                    errors.Add($"{at}: {kind} must be art/<file>.jpg|png|webp or an https URL");
                }
            }

            foreach (var argument in (t.Arguments ?? []).Append(t.Saves ?? ""))
            {
                foreach (Match m in Regex.Matches(argument, "\\{[A-Za-z]+\\}"))
                {
                    if (!Placeholders.Contains(m.Value))
                    {
                        errors.Add($"{at}: unknown placeholder {m.Value}");
                    }
                }
            }
        }

        return errors;
    }

    /// <summary>Replaces {game}, {userData} and {build} with the bundle's folders.</summary>
    public static string Resolve(string value, InstallPaths paths) => value
        .Replace("{game}", paths.Game, StringComparison.Ordinal)
        .Replace("{userData}", paths.UserData, StringComparison.Ordinal)
        .Replace("{build}", paths.Build, StringComparison.Ordinal);

    /// <summary>A release asset name pattern ('*' = anything) against a file name.</summary>
    public static bool AssetMatches(string pattern, string name) =>
        Regex.IsMatch(name, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase);
}

/// <summary>The folders of one title's bundle.</summary>
public sealed record InstallPaths(string Bundle)
{
    public string Build => Path.Combine(Bundle, "build");

    public string Game => Path.Combine(Bundle, "game");

    public string UserData => Path.Combine(Bundle, "user_data");

    public string Manifest => Path.Combine(Bundle, ManifestFolder.GameManifestFile);

    /// <summary>
    /// The game's bundle in whichever install folder holds it (GameFolders); a game not installed yet: its place in
    /// Any360's titles folder, where the store caches its artwork.
    /// </summary>
    public static InstallPaths For(string id) => new(GameFolders.BundleOf(id) ?? Path.Combine(LauncherPaths.TitlesRoot, id));

    /// <summary>The bundle a new install of the game gets in <paramref name="folder"/>.</summary>
    public static InstallPaths In(string folder, string id) => new(Path.Combine(folder, id));
}

/// <summary>
/// GitHub requests: a User-Agent (GitHub requires one) and, when
/// ANY360_GITHUB_TOKEN or GITHUB_TOKEN is set, that token — more requests an
/// hour, and the repositories a public request cannot see. Redirects to the
/// download host drop it (HttpClient does not forward Authorization across hosts).
/// </summary>
public static class GitHubAuth
{
    public static string? Token =>
        Environment.GetEnvironmentVariable("ANY360_GITHUB_TOKEN") is { Length: > 0 } token ? token
        : Environment.GetEnvironmentVariable("GITHUB_TOKEN") is { Length: > 0 } fallback ? fallback
        : null;

    public static void Apply(HttpClient http)
    {
        http.DefaultRequestHeaders.UserAgent.Add(new System.Net.Http.Headers.ProductInfoHeaderValue("Any360Launcher", "1.0"));
        if (Token is { } token)
        {
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }
    }
}

/// <summary>Reads the catalog: ANY360_CATALOG (a URL or a file) or the default URL, cached for offline starts.</summary>
public sealed class CatalogClient(HttpMessageHandler? handler = null)
{
    private readonly HttpClient _http = CreateClient(handler);

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var http = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null) { Timeout = TimeSpan.FromSeconds(20) };
        GitHubAuth.Apply(http);
        return http;
    }

    private static string CacheFile => Path.Combine(LauncherPaths.DataRoot, "catalog-cache.json");

    public static string Source => Environment.GetEnvironmentVariable("ANY360_CATALOG") is { Length: > 0 } source ? source : Catalog.DefaultUrl;

    /// <summary>A path of the catalog's repository ("art/x/cover.jpg") as a URL or file next to the catalog; https URLs as they are.</summary>
    public static string ResolveRelative(string value)
    {
        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        return Source.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? new Uri(new Uri(Source), value).ToString()
            : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Source))!, value));
    }

    public async Task<byte[]> ReadAsync(string location, CancellationToken cancel = default) =>
        location.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? await _http.GetByteArrayAsync(location, cancel)
            : await File.ReadAllBytesAsync(location, cancel);

    /// <summary>The catalog and, when it came from the cache or failed, why.</summary>
    public async Task<(CatalogFile Catalog, string? Problem)> LoadAsync()
    {
        string? problem = null;
        try
        {
            var text = Source.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? await _http.GetStringAsync(Source)
                : await File.ReadAllTextAsync(Source);
            var catalog = NetVueJson.Deserialize<CatalogFile>(text) ?? throw new InvalidDataException("empty catalog");
            var errors = Catalog.Validate(catalog);
            if (errors.Count == 0)
            {
                Directory.CreateDirectory(LauncherPaths.DataRoot);
                await File.WriteAllTextAsync(CacheFile, text);
                return (catalog, null);
            }

            problem = StoreText.T.Format("catalog.invalid", ("errors", string.Join("; ", errors.Take(3))));
        }
        catch (Exception e)
        {
            problem = StoreText.T.Format("catalog.unreachable", ("error", e.Message));
        }

        try
        {
            if (File.Exists(CacheFile) && NetVueJson.Deserialize<CatalogFile>(await File.ReadAllTextAsync(CacheFile)) is { } cached)
            {
                return (cached, StoreText.T.Format("catalog.cached", ("problem", problem)));
            }
        }
        catch
        {
            // no usable cache
        }

        return (new CatalogFile(1, []), problem);
    }
}
