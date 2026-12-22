using Microsoft.Extensions.DependencyInjection;

namespace LauncherUpdate;

/// <summary>
/// The launcher updates itself from its signed GitHub releases (see
/// <see cref="LauncherUpdater"/>). Only the Open edition lists this module:
/// the Steam edition is updated by Steam, a standalone launcher with its
/// game's release.
///
///   GET  /api/LauncherUpdate/state            what the client shows
///   POST /api/LauncherUpdate/check {auto}     look for a newer release (auto: the start-up check)
///   POST /api/LauncherUpdate/install          download, verify, install, restart
///   POST /api/LauncherUpdate/open             the release page in the browser
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly Lazy<LauncherUpdater> _updater = new(() => new LauncherUpdater());
    private IServiceProvider? _services;

    public string Name => "LauncherUpdate";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) { }

    public void UseServices(IServiceProvider services) => _services = services;

    public void MapApi(IPluginApiBuilder api)
    {
        api.MapGet("state", _ => _updater.Value.State(AutoCheck()));

        api.MapPost("check", async request =>
            (object?)await _updater.Value.CheckAsync(request.ReadJson<CheckBody>()?.Auto == true, AutoCheck()));

        api.MapPost("install", _ => _updater.Value.Install(GameRunning(), AutoCheck()));

        api.MapPost("open", _ =>
        {
            var state = _updater.Value.State(AutoCheck());
            var url = state.ReleaseUrl ?? $"https://github.com/{LauncherUpdater.Repository}/releases/latest";
            return new OpenResult(SystemShell.OpenUrl(url) is null, url);
        });
    }

    /// <summary>The option (Options › Interface), on unless set to "false".</summary>
    private bool AutoCheck() =>
        _services?.GetService<OptionsStore>()?.Snapshot().Global.GetValueOrDefault(LauncherUpdater.AutoCheckOption) != "false";

    private bool GameRunning() =>
        LauncherCore.GameRunnerHolder.From(_services) is { } runner && runner.Games().Any(g => runner.IsRunning(g.Id));
}

public sealed record CheckBody(bool Auto);

public sealed record OpenResult(bool Opened, string Url);
