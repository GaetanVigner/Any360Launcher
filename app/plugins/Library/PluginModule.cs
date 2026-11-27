using Microsoft.Extensions.DependencyInjection;

namespace Library;

/// <summary>The module's messages (Locales/*.json).</summary>
internal static class LibraryText
{
    public static readonly Texts T = new(typeof(LibraryText).Assembly);
}

/// <summary>
/// The multi-game library. Backend: a game source reading the user's library
/// folders, and their management (/api/Library/folders). Client (client/): the
/// library home (grid, search, "Récents"), the game list beside every game
/// page, and "Ajouter un jeu". Without this module the launcher is the
/// standalone one: just the games bundled with it.
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly LibraryFolders _folders = new();

    public string Name => "Library";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IGameSource>(_folders);

    public void MapApi(IPluginApiBuilder api)
    {
        // GET  folders                 the folders the user added, with the games found in each
        // POST folders {path}          adds a game's folder, a folder of games, or one manifest
        // POST folders/remove {path}
        api.MapGet("folders", _ => _folders.Describe());
        api.MapPost("folders", request => _folders.Add(request.ReadJson<FolderBody>()?.Path));
        api.MapPost("folders/remove", request => _folders.Remove(request.ReadJson<FolderBody>()?.Path));
    }
}

public sealed record FolderBody(string? Path);

public sealed record FolderView(string Path, bool Exists, List<string> Games);

public sealed record FolderResult(bool Ok, string? Error, List<string> Games);

public sealed record LibrarySettings(List<string> Folders);

/// <summary>
/// Where the library's games come from:
///   - %APPDATA%\Any360Launcher\library (created on first run): manifests dropped there;
///   - the install folders (GameFolders: the launcher's, Any360's titles folder,
///     the ones the player created): the games the Store installed, or Any360's
///     tools prepared, always, without being added;
///   - the folders the user added from the launcher (library.json): a game's
///     install folder (its any360.game.json), a folder of games, or one manifest file;
///   - every folder in ANY360_LIBRARY (separated like PATH): a games drive, a dev checkout.
/// </summary>
public sealed class LibraryFolders : IGameSource
{
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly Lock _gate = new();

    private static string SettingsFile => Path.Combine(LauncherPaths.DataRoot, "library.json");

    public IEnumerable<GameManifest> Load()
    {
        var home = Path.Combine(LauncherPaths.DataRoot, "library");
        Directory.CreateDirectory(home);
        var games = ManifestFolder.Read(home).ToList();
        foreach (var folder in GameFolders.All())
        {
            games.AddRange(ManifestFolder.Scan(folder));
        }

        foreach (var folder in Folders())
        {
            games.AddRange(GamesIn(folder));
        }

        var extra = Environment.GetEnvironmentVariable("ANY360_LIBRARY");
        if (!string.IsNullOrWhiteSpace(extra))
        {
            foreach (var folder in extra.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                games.AddRange(ManifestFolder.Read(folder));
            }
        }

        return games;
    }

    /// <summary>The folders the user added, in the order they were added.</summary>
    public List<string> Folders()
    {
        lock (_gate)
        {
            try
            {
                return File.Exists(SettingsFile)
                    ? NetVueJson.Deserialize<LibrarySettings>(File.ReadAllText(SettingsFile))?.Folders ?? []
                    : [];
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[library] Unreadable {SettingsFile}: {e.Message}");
                return [];
            }
        }
    }

    public List<FolderView> Describe() =>
        [.. Folders().Select(f => new FolderView(f, Directory.Exists(f) || File.Exists(f), [.. GamesIn(f).Select(g => g.Title)]))];

    public FolderResult Add(string? input)
    {
        if (Normalize(input) is not { } path)
        {
            return new FolderResult(false, LibraryText.T["badPath"], []);
        }

        if (!Directory.Exists(path) && !File.Exists(path))
        {
            return new FolderResult(false, LibraryText.T["noFolder"], []);
        }

        var games = GamesIn(path).Select(g => g.Title).ToList();
        if (games.Count == 0)
        {
            return new FolderResult(false, LibraryText.T.Format("noGame", ("file", ManifestFolder.GameManifestFile)), []);
        }

        lock (_gate)
        {
            var folders = Folders();
            if (folders.Contains(path, PathComparer))
            {
                return new FolderResult(false, LibraryText.T["already"], games);
            }

            folders.Add(path);
            Save(folders);
        }

        return new FolderResult(true, null, games);
    }

    public FolderResult Remove(string? input)
    {
        lock (_gate)
        {
            var folders = Folders();
            var removed = Normalize(input) is { } path && folders.RemoveAll(f => PathComparer.Equals(f, path)) > 0;
            if (removed)
            {
                Save(folders);
            }

            return removed ? new FolderResult(true, null, []) : new FolderResult(false, LibraryText.T["notInLibrary"], []);
        }
    }

    /// <summary>A manifest file, or the games under a folder.</summary>
    private static IEnumerable<GameManifest> GamesIn(string path) =>
        File.Exists(path) ? ManifestFolder.ReadFile(path) : ManifestFolder.Scan(path);

    private static string? Normalize(string? input)
    {
        var trimmed = input?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static void Save(List<string> folders)
    {
        Directory.CreateDirectory(LauncherPaths.DataRoot);
        File.WriteAllBytes(SettingsFile, NetVueJson.SerializeToUtf8Bytes(new LibrarySettings(folders)));
    }
}
