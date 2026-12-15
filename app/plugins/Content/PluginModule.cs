using Microsoft.Extensions.DependencyInjection;

namespace Content;

/// <summary>The module's messages (Locales/*.json).</summary>
internal static class ContentText
{
    public static readonly Texts T = new(typeof(ContentText).Assembly);
}

/// <summary>
/// Content: a game's add-on packs (Xbox 360 Marketplace content, "DLC"), for every port. The player adds the STFS
/// package file they own; the module reads its header (title ID, content type, content ID, display name), accepts only
/// Marketplace content of this game, checks every block against the package's hash tree and installs it where the
/// runtime's content manager looks for it (<see cref="ContentStore"/>). The game only enumerates it. Known packs and
/// the packs a port cannot use come from the game manifest's "dlc" (the catalog's, for store games).
///
///   GET  list?id=…                 the game's packs: installed and known, and whether packs can be added
///   POST pick                      the system's file dialog: {path} or {path: null}
///   POST install {id, path}        checks the package, then installs it in the background (job)
///   GET  job?id=…                  the install's progress / result
///   POST cancel {id}               stops an install (the installed packs stay as they were)
///   POST remove {id, contentId}    removes one installed pack (nothing else)
///
/// Adds "dlc" (the number of installed packs) to each game that has some. Client: the game page's
/// "Downloadable content" section.
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly ContentStore _store = new();

    public string Name => "Content";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IGameDetails>(_store);

    public void UseServices(IServiceProvider services) => _store.Use(services);

    public void MapApi(IPluginApiBuilder api)
    {
        api.MapGet("list", query => _store.List(query.GetValueOrDefault("id", "")));
        api.MapPost("pick", async _ =>
            (object?)new PickedPackage(await FilePicker.PickFileAsync(ContentText.T["pickTitle"], ContentText.T["pickFilter"], "*")));
        api.MapPost("install", request =>
        {
            var body = request.ReadJson<ContentRequest>();
            return _store.Install(body?.Id ?? "", body?.Path ?? "");
        });
        api.MapGet("job", query => (object?)_store.Jobs.Get(query.GetValueOrDefault("id", "")));
        api.MapPost("cancel", request => new ContentResult(_store.Jobs.Cancel(request.ReadJson<ContentRequest>()?.Id ?? ""), null));
        api.MapPost("remove", request =>
        {
            var body = request.ReadJson<ContentRequest>();
            return _store.Remove(body?.Id ?? "", body?.ContentId ?? "");
        });
    }
}

public sealed record ContentRequest(string? Id, string? Path = null, string? ContentId = null);

public sealed record PickedPackage(string? Path);

public sealed record ContentResult(bool Ok, string? Error);
