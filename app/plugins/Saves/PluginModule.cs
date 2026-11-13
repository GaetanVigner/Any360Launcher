using Microsoft.Extensions.DependencyInjection;

namespace Saves;

/// <summary>
/// Saves: a game's save folder (manifest "saves") is snapshotted around each
/// session and kept in sync with the "meta-save" folder of the edition or the
/// user (option savesSyncFolder). Client: the "Sauvegardes" section of a game
/// page and the sync folder in Options › Interface.
///
///   GET  state?id=           tracked?, snapshots, sync folder and last result
///   POST snapshot {id}       snapshot now
///   POST restore {id, name}  put a snapshot back (the current saves are snapshotted first)
///   POST sync {id}           sync now
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly SaveService _saves = new(new SaveStore(LauncherPaths.DataRoot));

    public string Name => "Saves";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ISessionObserver>(_saves);
        services.AddSingleton<IGameDetails>(_saves);
    }

    public void UseServices(IServiceProvider services) => _saves.Use(services);

    public void MapApi(IPluginApiBuilder api)
    {
        api.MapGet("state", query => _saves.State(query.GetValueOrDefault("id", "")));
        api.MapPost("snapshot", request => _saves.SnapshotNow(request.ReadJson<SaveRequest>()?.Id));
        api.MapPost("restore", request => _saves.Restore(request.ReadJson<SaveRequest>()));
        api.MapPost("sync", request => _saves.SyncNow(request.ReadJson<SaveRequest>()?.Id));
    }
}

public sealed record SaveRequest(string? Id, string? Name);

public sealed record SaveResult(bool Ok, string Message);

public sealed record SaveStateView(bool Tracked, string? Folder, List<SnapshotInfo> Snapshots, string? SyncFolder, SyncState Sync);

/// <summary>The module's behaviour, with the launcher's services it needs resolved at use time.</summary>
public sealed class SaveService(SaveStore store) : ISessionObserver, IGameDetails
{
    public const string SyncFolderOption = "savesSyncFolder";

    private IServiceProvider? _services;

    public void Use(IServiceProvider services) => _services = services;

    private GameRunner? Runner => _services?.GetService<LauncherCore.GameRunnerHolder>()?.Runner;

    private GameManifest? Find(string? id) => id is { Length: > 0 } ? Runner?.Find(id) : null;

    public string? SyncFolder(GameManifest game)
    {
        var value = _services?.GetService<OptionsStore>()?.Effective(game.Id).GetValueOrDefault(SyncFolderOption);
        return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(Edition.Expand(value.Trim()));
    }

    // ---- around a session -------------------------------------------------

    public void Starting(GameManifest game)
    {
        if (game.ResolveSaves() is { } folder)
        {
            store.Snapshot(game.Id, folder, "avant la session");
            Report(game, store.Sync(game.Id, game.Title, folder, SyncFolder(game)));
        }
    }

    public void Started(GameManifest game)
    {
    }

    public void Ended(GameManifest game, TimeSpan duration)
    {
        if (game.ResolveSaves() is { } folder)
        {
            store.Snapshot(game.Id, folder, "fin de session");
            Report(game, store.Sync(game.Id, game.Title, folder, SyncFolder(game)));
        }
    }

    private static void Report(GameManifest game, SyncResult result)
    {
        if (result.Status is "conflict" or "error")
        {
            Console.Error.WriteLine($"[saves] {game.Id}: {result.Message}");
        }
    }

    public void Describe(GameManifest game, IDictionary<string, object?> view) =>
        view["savesTracked"] = game.ResolveSaves() is not null;

    // ---- routes -------------------------------------------------------------

    public SaveStateView State(string id)
    {
        if (Find(id) is not { } game || game.ResolveSaves() is not { } folder)
        {
            return new SaveStateView(false, null, [], null, new SyncState(null, null, null, null));
        }

        return new SaveStateView(true, folder, store.Snapshots(game.Id), SyncFolder(game), store.State(game.Id));
    }

    public SaveResult SnapshotNow(string? id)
    {
        if (Find(id) is not { } game || game.ResolveSaves() is not { } folder)
        {
            return new SaveResult(false, "Ce jeu ne déclare pas de dossier de sauvegarde.");
        }

        return store.Snapshot(game.Id, folder, "manuel") is null
            ? new SaveResult(true, "Rien de nouveau depuis le dernier instantané.")
            : new SaveResult(true, "Instantané créé.");
    }

    public SaveResult Restore(SaveRequest? request)
    {
        if (Find(request?.Id) is not { } game || game.ResolveSaves() is not { } folder || request?.Name is not { Length: > 0 } name)
        {
            return new SaveResult(false, "Requête invalide.");
        }

        if (Runner?.IsRunning(game.Id) == true)
        {
            return new SaveResult(false, "Quittez le jeu avant de restaurer une sauvegarde.");
        }

        try
        {
            store.Restore(game.Id, folder, name);
            return new SaveResult(true, "Sauvegarde restaurée. L'état précédent est dans les instantanés.");
        }
        catch (Exception e)
        {
            return new SaveResult(false, e.Message);
        }
    }

    public SaveResult SyncNow(string? id)
    {
        if (Find(id) is not { } game || game.ResolveSaves() is not { } folder)
        {
            return new SaveResult(false, "Ce jeu ne déclare pas de dossier de sauvegarde.");
        }

        if (Runner?.IsRunning(game.Id) == true)
        {
            return new SaveResult(false, "Le jeu est lancé : la synchronisation se fera à sa fermeture.");
        }

        var result = store.Sync(game.Id, game.Title, folder, SyncFolder(game));
        return new SaveResult(result.Status is not ("error" or "disabled"), result.Message);
    }
}
