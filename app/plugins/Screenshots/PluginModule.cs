using Microsoft.Extensions.DependencyInjection;

namespace Screenshots;

/// <summary>The module's messages (Locales/*.json).</summary>
internal static class ScreenshotsText
{
    public static readonly Texts T = new(typeof(ScreenshotsText).Assembly);
}

/// <summary>
/// Screenshots: the player's screenshots of a game on its page. Any360's screenshot key (F5, bind_any360_screenshot)
/// writes them to &lt;user data&gt;/screenshots (any360_&lt;n&gt;.png), the title's user data folder that
/// GameManifest.ResolveTitleUserData finds the same way on every system (the manifest's userData, its
/// --user_data_root argument, else the runtime's default). Images are served by the core's user-image route.
///
///   GET  list?id=…        the game's screenshots, newest first, with their folder
///   POST open {id}        that folder in the system's file manager (made if missing)
///
/// Adds "screenshots" (their count) to each game that has some. Client: the game page's "Captures d'écran" section.
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly ScreenshotService _service = new();

    public string Name => "Screenshots";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IGameDetails>(_service);

    public void UseServices(IServiceProvider services) => _service.Use(services);

    public void MapApi(IPluginApiBuilder api)
    {
        api.MapGet("list", query => _service.List(query.GetValueOrDefault("id", "")));
        api.MapPost("open", request => _service.Open(request.ReadJson<ScreenshotRequest>()?.Id ?? ""));
    }
}

public sealed record ScreenshotRequest(string? Id);

/// <summary>One screenshot: its file name, its URL (the core's user-image route, dated), when it was taken (ISO 8601, UTC), its size.</summary>
public sealed record ScreenshotView(string Name, string Url, string TakenAt, long Bytes);

/// <summary>A game's screenshots, newest first, and where they are (null: the game has no user data folder).</summary>
public sealed record ScreenshotList(List<ScreenshotView> Items, string? Folder);

public sealed record ScreenshotResult(bool Ok, string? Error);

public sealed class ScreenshotService(Func<string>? userFolder = null) : IGameDetails
{
    /// <summary>The folder under the title's user data that Any360's screenshot key writes to.</summary>
    public const string FolderName = "screenshots";

    private IServiceProvider? _services;

    public void Use(IServiceProvider services) => _services = services;

    private GameManifest? Find(string id) =>
        id.Length > 0 ? LauncherCore.GameRunnerHolder.From(_services)?.Find(id) : null;

    /// <summary>The game's screenshot folder, absolute, or null when it has no user data folder.</summary>
    public string? Folder(GameManifest game) =>
        game.ResolveTitleUserData(userFolder) is { } root ? Path.Combine(root, FolderName) : null;

    /// <summary>The image files of the folder (the types the image routes serve), newest first.</summary>
    public List<FileInfo> Files(GameManifest game)
    {
        if (Folder(game) is not { } folder || !Directory.Exists(folder))
        {
            return [];
        }

        try
        {
            return [.. new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => GameManifest.ImageTypes.ContainsKey(f.Extension))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[screenshots] Unreadable {folder}: {e.Message}");
            return [];
        }
    }

    public void Describe(GameManifest game, IDictionary<string, object?> view)
    {
        var count = Files(game).Count;
        if (count > 0)
        {
            view["screenshots"] = count;
        }
    }

    public ScreenshotList List(string id)
    {
        if (Find(id) is not { } game)
        {
            return new ScreenshotList([], null);
        }

        var items = Files(game).Select(f => new ScreenshotView(
            f.Name,
            $"/api/launcher/user-image?id={Uri.EscapeDataString(game.Id)}&path={Uri.EscapeDataString(FolderName + "/" + f.Name)}&v={f.LastWriteTimeUtc.Ticks}",
            f.LastWriteTimeUtc.ToString("o"),
            f.Length)).ToList();
        return new ScreenshotList(items, Folder(game));
    }

    public ScreenshotResult Open(string id)
    {
        if (Find(id) is not { } game)
        {
            return new ScreenshotResult(false, ScreenshotsText.T["unknownGame"]);
        }

        if (Folder(game) is not { } folder)
        {
            return new ScreenshotResult(false, ScreenshotsText.T["noUserData"]);
        }

        var error = SystemShell.OpenFolder(folder);
        return new ScreenshotResult(error is null, error);
    }
}
