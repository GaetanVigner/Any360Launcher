using Microsoft.Extensions.DependencyInjection;

namespace GitHubUpdates;

/// <summary>
/// A game's update history from its repository's GitHub releases
/// (GET /api/GitHubUpdates/releases?id=…). Client: the "Mises à jour" section
/// of a game page. Later: downloading and installing a new build.
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly GitHubReleases _releases = new();
    private IServiceProvider? _services;

    public string Name => "GitHubUpdates";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) { }

    public void UseServices(IServiceProvider services) => _services = services;

    public void MapApi(IPluginApiBuilder api)
    {
        api.MapGet("releases", async query =>
        {
            var runner = _services?.GetService<LauncherCore.GameRunnerHolder>()?.Runner;
            var game = runner?.Find(query.GetValueOrDefault("id", ""));

            // (object?) so the lambda is a Task<object?> handler — see IPluginApiBuilder.
            return (object?)(game?.Repo is { Length: > 0 } repo
                ? await _releases.ForAsync(repo, game.Version)
                : new List<ReleaseView>());
        });
    }
}
