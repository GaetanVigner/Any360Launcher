using Microsoft.Extensions.DependencyInjection;
using NetVue.Engine;

namespace Any360Launcher.Core;

public sealed record LaunchBody(string Id);

public sealed record LaunchResult(bool Started, string? Error);

public sealed record OptionChange(string? Game, string Key, string? Value);

public sealed record ActivateBody(string? Id, string? Path);

public sealed record PickedFile(string? Path);

/// <summary>Options for the client. Features: the game's supported features (GameFeatures), null for every one (no game).</summary>
public sealed record GameOptions(Dictionary<string, string> Global, Dictionary<string, string> Overrides, List<string> Arguments,
    List<string>? Features = null);

/// <summary>
/// Wires the core into a NetVue app — the same two calls for every edition and
/// both hosts (Photino for development, Tauri for releases):
///
/// <code>
/// ConfigureServices = LauncherCore.AddServices,
/// ConfigureRoutes   = LauncherCore.MapRoutes,
/// </code>
///
/// Routes, under /api/launcher:
///   GET  games                 every game (core fields + module fields)
///   GET  environment           edition, OS, started by Steam, TV mode (Steam Deck / Big Picture)
///   POST launch {id}
///   GET  options?game=…        global values, the game's overrides, its command line
///   POST options {game?, key, value}   value null = back to global / removed
///   GET  art?id=…&amp;kind=cover|hero      a game's artwork file (see GameManifest.LocalImage)
///   GET  asset?id=…&amp;path=…             any image of the game's folder (achievement icons…)
///   GET  bundle-art?id=…&amp;kind=cover|hero  an Any360 title bundle's artwork, installed or not (the store)
///   GET  user-image?id=…&amp;path=…        an image of the title's user data (its screenshots; GameManifest.UserDataImage)
///   POST activate {id, path}   installs a "needs-disc" game's files from its disc image or folder (a job)
///   POST pick                  the system's file dialog for a disc image: {path} or {path: null}
///   GET  jobs                  every activation's progress
///   POST cancel {id}
/// </summary>
public static class LauncherCore
{
    public static void AddServices(IServiceCollection services, string contentRoot) =>
        AddServices(services, () => contentRoot);

    /// <summary>Same, with the app folder resolved when needed (see BundledGameSource).</summary>
    public static void AddServices(IServiceCollection services, Func<string> contentRoot)
    {
        // Instances, not types: they must survive the host rebuilding its
        // container after module composition (see GameRunner).
        var edition = new Edition(contentRoot);
        var options = new OptionsStore(() => edition.Defaults, DeviceDefaults.Current);
        services.AddSingleton(edition);
        services.AddSingleton(options);
        Localization.Use(() => options.Snapshot().Global.GetValueOrDefault(Localization.OptionKey));
        services.AddSingleton<IGameSource>(new BundledGameSource(contentRoot));
        services.AddSingleton(new GameRunnerHolder(options));
    }

    public static void MapRoutes(INetVueRouteBuilder routes, IServiceProvider services)
    {
        GameRunner Runner() => services.GetRequiredService<GameRunnerHolder>().For(services);

        routes.MapGet("/api/launcher/games", _ =>
        {
            var runner = Runner();
            return runner.Games().Select(runner.View).ToList();
        });

        routes.MapGet("/api/launcher/environment", _ =>
            EnvironmentProbe.Describe(services.GetRequiredService<Edition>()));

        routes.MapPost("/api/launcher/launch", request =>
        {
            var body = request.ReadJson<LaunchBody>();
            if (body is null || string.IsNullOrWhiteSpace(body.Id))
            {
                return new LaunchResult(false, CoreText.T["badRequestId"]);
            }

            var error = Runner().Launch(body.Id);
            return new LaunchResult(error is null, error);
        });

        routes.MapPost("/api/launcher/activate", request =>
        {
            var body = request.ReadJson<ActivateBody>();
            var error = Runner().Activate(body?.Id ?? "", body?.Path);
            return new LaunchResult(error is null, error);
        });

        routes.MapPost("/api/launcher/pick", async _ =>
            (object?)new PickedFile(await FilePicker.PickFileAsync(CoreText.T["pickDiscTitle"], CoreText.T["pickDiscFilter"], "*.iso")));

        routes.MapGet("/api/launcher/jobs", _ => Runner().Jobs.All());

        routes.MapPost("/api/launcher/cancel", request =>
            new LaunchResult(Runner().Jobs.Cancel(request.ReadJson<LaunchBody>()?.Id ?? ""), null));

        routes.Map("GET", "/api/launcher/art", request =>
        {
            var game = Runner().Find(request.Query.GetValueOrDefault("id") ?? "");
            var path = game?.LocalImage(request.Query.GetValueOrDefault("kind") ?? "");
            if (path is null)
            {
                return Task.FromResult(NetVueResponse.NotFound());
            }

            return Task.FromResult(new NetVueResponse
            {
                ContentType = GameManifest.ImageTypes[Path.GetExtension(path)],
                Body = File.ReadAllBytes(path),
                // The URL carries the file's date (v=…), so a changed image gets a new URL.
                Headers = new Dictionary<string, string> { ["Cache-Control"] = "max-age=31536000, immutable" },
            });
        });

        routes.Map("GET", "/api/launcher/asset", request =>
        {
            var game = Runner().Find(request.Query.GetValueOrDefault("id") ?? "");
            var path = game?.LocalAsset(request.Query.GetValueOrDefault("path") ?? "");
            return Task.FromResult(path is null
                ? NetVueResponse.NotFound()
                : new NetVueResponse
                {
                    ContentType = GameManifest.ImageTypes[Path.GetExtension(path)],
                    Body = File.ReadAllBytes(path),
                    Headers = new Dictionary<string, string> { ["Cache-Control"] = "max-age=86400" },
                });
        });

        routes.Map("GET", "/api/launcher/user-image", request =>
        {
            var game = Runner().Find(request.Query.GetValueOrDefault("id") ?? "");
            var path = game?.UserDataImage(request.Query.GetValueOrDefault("path") ?? "");
            return Task.FromResult(path is null
                ? NetVueResponse.NotFound()
                : new NetVueResponse
                {
                    ContentType = GameManifest.ImageTypes[Path.GetExtension(path)],
                    Body = File.ReadAllBytes(path),
                    // The URL carries the file's date (v=…), as the artwork's does.
                    Headers = new Dictionary<string, string> { ["Cache-Control"] = "max-age=31536000, immutable" },
                });
        });

        routes.Map("GET", "/api/launcher/bundle-art", request =>
        {
            var path = BundleArt(request.Query.GetValueOrDefault("id") ?? "", request.Query.GetValueOrDefault("kind") ?? "");
            return Task.FromResult(path is null
                ? NetVueResponse.NotFound()
                : new NetVueResponse
                {
                    ContentType = GameManifest.ImageTypes[Path.GetExtension(path)],
                    Body = File.ReadAllBytes(path),
                    Headers = new Dictionary<string, string> { ["Cache-Control"] = "max-age=31536000, immutable" },
                });
        });

        routes.MapGet("/api/launcher/options", request =>
        {
            var store = services.GetRequiredService<OptionsStore>();
            var snapshot = store.Snapshot();
            var gameId = request.Query.GetValueOrDefault("game");
            var game = gameId is null ? null : Runner().Find(gameId);
            return new GameOptions(
                snapshot.Global,
                gameId is not null && snapshot.Games.TryGetValue(gameId, out var overrides) ? overrides : [],
                game is null ? [] : [.. Runner().ArgumentsFor(game)],
                game is null ? null : [.. GameFeatures.All.Where(f => f == GameFeatures.FrameRate ? Any360Options.LimitsFrameRate(game) : game.Supports(f))]);
        });

        routes.MapPost("/api/launcher/options", request =>
        {
            var change = request.ReadJson<OptionChange>();
            if (change is null || string.IsNullOrWhiteSpace(change.Key))
            {
                return new LaunchResult(false, CoreText.T["badRequestKey"]);
            }

            services.GetRequiredService<OptionsStore>().Set(change.Game, change.Key, change.Value);
            return new LaunchResult(true, null);
        });
    }

    /// <summary>
    /// A title bundle's cover or hero (&lt;bundle&gt;/art/&lt;kind&gt;.jpg|png|webp; not installed: the store's cache in TitlesRoot),
    /// installed or not — the store shows games before they are. Ids are
    /// lowercase letters, digits and dashes; nothing outside art/ is served.
    /// </summary>
    public static string? BundleArt(string id, string kind)
    {
        if (kind is not ("cover" or "hero") || id.Length is 0 or > 41 || !id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
        {
            return null;
        }

        var folder = Path.Combine(GameFolders.BundleOf(id) ?? Path.Combine(LauncherPaths.TitlesRoot, id), "art");
        return GameManifest.ImageTypes.Keys.Select(ext => Path.Combine(folder, kind + ext)).FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Holds the single GameRunner across container rebuilds: created on first
    /// use with the swappable provider, so it resolves modules' sources and
    /// observers from whichever container is current.
    /// </summary>
    public sealed class GameRunnerHolder(OptionsStore options)
    {
        private GameRunner? _runner;

        /// <summary>The runner, once the routes exist; modules read it from here (see GitHubUpdates).</summary>
        public GameRunner? Runner => _runner;

        public GameRunner For(IServiceProvider services) => _runner ??= new GameRunner(services, options);

        /// <summary>
        /// The runner, for a module: created if no route has asked for it yet
        /// (a module's route can be the first request of the session).
        /// </summary>
        public static GameRunner? From(IServiceProvider? services) =>
            services?.GetService<GameRunnerHolder>() is { } holder ? holder.For(services) : null;
    }
}
