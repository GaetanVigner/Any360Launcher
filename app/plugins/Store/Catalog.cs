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
///     "options": [ { "key": "fpsLimit", "argument": "--crackdown_frame_rate={value}" } ],
///     "saves": "{userData}"
/// } ] }
/// </code>
///
/// Placeholders: {game} the disc files, {userData} the port's user data,
/// {build} the downloaded build — all in the title's bundle
/// (LauncherPaths.TitlesRoot/&lt;id&gt;).
/// </summary>
public sealed record CatalogFile(int Version, List<CatalogTitle> Titles);

public sealed record CatalogTitle(
    string Id,
    string Title,
    string? TitleId,
    string Repo,
    string? Description,
    CatalogDisc Disc,
    List<CatalogAsset> Assets,
    List<CatalogExecutable> Executable,
    List<string>? Arguments,
    List<ManifestOption>? Options,
    string? Saves);

public sealed record CatalogDisc(string XexSha256, long XexSize, List<string>? Excluded);

public sealed record CatalogAsset(string Os, string Name);

public sealed record CatalogExecutable(string Os, string Path);

public static partial class Catalog
{
    public const string DefaultUrl = "https://raw.githubusercontent.com/GaetanVigner/Any360Catalog/main/catalog.json";
    public static readonly string[] Placeholders = ["{game}", "{userData}", "{build}"];

    public static string CurrentOs =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,40}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[0-9A-Fa-f]{64}$")]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepoPattern();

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

    public static InstallPaths For(string id) => new(Path.Combine(LauncherPaths.TitlesRoot, id));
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

            problem = "Catalogue invalide : " + string.Join(" ; ", errors.Take(3));
        }
        catch (Exception e)
        {
            problem = $"Catalogue injoignable : {e.Message}";
        }

        try
        {
            if (File.Exists(CacheFile) && NetVueJson.Deserialize<CatalogFile>(await File.ReadAllTextAsync(CacheFile)) is { } cached)
            {
                return (cached, problem + " (dernière version connue affichée)");
            }
        }
        catch
        {
            // no usable cache
        }

        return (new CatalogFile(1, []), problem);
    }
}
