using Microsoft.Extensions.DependencyInjection;

namespace Store;

/// <summary>The module's messages (Locales/*.json).</summary>
internal static class StoreText
{
    public static readonly Texts T = new(typeof(StoreText).Assembly);
}

/// <summary>
/// Store: the Any360 ports of the catalog (GaetanVigner/Any360Catalog), and
/// installing one with nothing but its disc — download the port, give the
/// .iso, play. Installed titles live in Any360's bundles folder, which the
/// Library reads by default, so they show up in the library at once.
///
///   GET  catalog                 every title with its state (available, needs-disc, installed…) and job
///   POST install {id}            downloads the latest release of the port (a background job)
///   POST activate {id, path}     installs the game files from the disc image or folder (a background job)
///   POST pick {}                 the system's file dialog for a disc image; {path} or {path: null}
///   GET  jobs                    every job's progress
///   POST cancel {id}
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly StoreService _store = new(new CatalogClient(), new Installer(), new JobRegistry());

    public string Name => "Store";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) { }

    public void MapApi(IPluginApiBuilder api)
    {
        api.MapGet("catalog", async _ => (object?)await _store.CatalogAsync());
        api.MapPost("install", request => _store.Install(request.ReadJson<StoreRequest>()));
        api.MapPost("activate", request => _store.Activate(request.ReadJson<StoreRequest>()));
        api.MapPost("pick", async _ => (object?)new PickResult(await FilePicker.PickFileAsync("Choisir l'image du disque", "Image disque Xbox 360", "*.iso")));
        api.MapGet("jobs", _ => _store.Jobs.All());

        // The install folders (GameFolders): listed with their free space and games; "add" opens the system's
        // folder dialog. The folder of an install becomes the default.
        api.MapGet("folders", _ => GameFolders.Describe());
        api.MapPost("folders/add", async _ => (object?)FoldersApi.Added(await FilePicker.PickFolderAsync(StoreText.T["folders.pickTitle"])));
        api.MapPost("folders/default", request => FoldersApi.Result(GameFolders.SetDefault(request.ReadJson<StoreRequest>()?.Path)));
        api.MapPost("folders/remove", request => FoldersApi.Result(GameFolders.Remove(request.ReadJson<StoreRequest>()?.Path)));
        api.MapPost("cancel", request => new StoreResult(_store.Jobs.Cancel(request.ReadJson<StoreRequest>()?.Id ?? ""), null));
    }
}

public sealed record StoreRequest(string? Id, string? Path, string? Folder = null);

/// <summary>An install-folder change: its error in the current language, the folder concerned, the folders now.</summary>
public sealed record FoldersResult(bool Ok, string? Error, string? Folder, List<GameFolderView> Folders);

public static class FoldersApi
{
    public static FoldersResult Result(string? error, string? folder = null) =>
        new(error is null, error is null ? null : StoreText.T[$"folders.{error}"], folder, GameFolders.Describe());

    /// <summary>The folder the player chose (null: dialog cancelled, nothing changes).</summary>
    public static FoldersResult Added(string? chosen)
    {
        if (chosen is null)
        {
            return new FoldersResult(false, null, null, GameFolders.Describe());
        }

        var (folder, error) = GameFolders.Add(chosen);
        return Result(error, folder);
    }
}

public sealed record StoreResult(bool Ok, string? Error);

public sealed record PickResult(string? Path);

/// <summary>A catalog title for the client. State: its install state; ReleaseState: the catalog's alpha, beta or release.</summary>
public sealed record StoreTitleView(string Id, string Title, string? TitleId, string Repo, string? Description, string State, string? Version, JobView? Job, string? CoverUrl, string? HeroUrl, string? ReleaseState = null);

public sealed record StoreCatalogView(List<StoreTitleView> Titles, string? Problem, string Source);

public sealed class StoreService(CatalogClient catalog, Installer installer, JobRegistry jobs)
{
    private CatalogFile _last = new(1, []);

    public JobRegistry Jobs => jobs;

    public async Task<StoreCatalogView> CatalogAsync()
    {
        var (file, problem) = await catalog.LoadAsync();
        _last = file;

        // Covers and banners into the bundles: a few small files, in parallel, at most a few seconds.
        var art = Task.WhenAll(file.Titles.Select(async t =>
        {
            // New artwork, or a catalog entry changed (release state, packs, features, options, arguments), for a game already installed: its manifest follows.
            if (await StoreArt.SyncAsync(t, catalog) > 0 || Installer.ManifestIsBehind(t))
            {
                Installer.WriteManifestIfReady(t);
            }
        }));
        await Task.WhenAny(art, Task.Delay(TimeSpan.FromSeconds(8)));

        return new StoreCatalogView(
            [.. file.Titles.Select(t => new StoreTitleView(t.Id, t.Title, t.TitleId, t.Repo, t.Description, Installer.State(t),
                Installer.ReadRelease(InstallPaths.For(t.Id))?.Tag, jobs.Get(t.Id), StoreArt.Url(t.Id, "cover"), StoreArt.Url(t.Id, "hero"), t.State))],
            problem,
            CatalogClient.Source);
    }

    /// <summary>A requested install folder: one of the list (it becomes the default), or none asked.</summary>
    private static bool Folder(string? requested, out string? folder)
    {
        folder = null;
        if (string.IsNullOrWhiteSpace(requested))
        {
            return true;
        }

        folder = GameFolders.Listed(requested);
        if (folder is not null)
        {
            GameFolders.SetDefault(folder);
        }

        return folder is not null;
    }

    private CatalogTitle? Find(string? id) =>
        _last.Titles.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public StoreResult Install(StoreRequest? request)
    {
        if (Find(request?.Id) is not { } title)
        {
            return new StoreResult(false, StoreText.T["unknownGame"]);
        }

        if (!Folder(request?.Folder, out var folder))
        {
            return new StoreResult(false, StoreText.T["folders.unknown"]);
        }

        var error = jobs.Start(title.Id, "install", (progress, cancel) => installer.DownloadBuildAsync(title, folder, progress, cancel));
        return new StoreResult(error is null, error);
    }

    public StoreResult Activate(StoreRequest? request)
    {
        if (Find(request?.Id) is not { } title)
        {
            return new StoreResult(false, StoreText.T["unknownGame"]);
        }

        if (string.IsNullOrWhiteSpace(request?.Path))
        {
            return new StoreResult(false, CoreText.T["chooseDiscImage"]);
        }

        if (!Folder(request.Folder, out var folder))
        {
            return new StoreResult(false, StoreText.T["folders.unknown"]);
        }

        var path = request.Path.Trim().Trim('"');
        var error = jobs.Start(title.Id, "activate", (progress, cancel) => installer.ActivateDiscAsync(title, path, folder, progress, cancel));
        return new StoreResult(error is null, error);
    }
}
