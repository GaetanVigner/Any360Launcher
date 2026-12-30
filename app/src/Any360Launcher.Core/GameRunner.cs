using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Any360Launcher.Core;

/// <summary>
/// The core's one job: find a game and start it with its options. Every
/// IGameSource is asked for games; starting one passes the manifest's own
/// arguments, then its mapped options (global + overrides), then Any360's
/// own switches (Any360Options), then what modules add (ILaunchArguments),
/// then the game's free "launchArguments" option; every ISessionObserver hears about the
/// start and the end.
///
/// Registered as an instance by the host, never by type: the host rebuilds its
/// container once modules are composed, and the running games must survive
/// that. Modules' implementations are resolved from the (swappable) provider
/// at use time, so they are always the final ones.
/// </summary>
public sealed class GameRunner(IServiceProvider services, OptionsStore options)
{
    private readonly ConcurrentDictionary<string, Process> _running = new(StringComparer.OrdinalIgnoreCase);

    public bool IsRunning(string id) => _running.ContainsKey(id);

    /// <summary>Every game from every source, first source wins on a duplicate id, by title.</summary>
    public IReadOnlyList<GameManifest> Games()
    {
        var games = new Dictionary<string, GameManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in services.GetServices<IGameSource>())
        {
            try
            {
                foreach (var game in source.Load())
                {
                    games.TryAdd(game.Id, game);
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[games] Source {source.GetType().Name} failed: {e.Message}");
            }
        }

        return [.. games.Values.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    public GameManifest? Find(string id) =>
        Games().FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>A game as the client sees it: the core fields, then whatever modules add.</summary>
    public Dictionary<string, object?> View(GameManifest game)
    {
        var view = new Dictionary<string, object?>
        {
            ["id"] = game.Id,
            ["title"] = game.Title,
            ["state"] = IsRunning(game.Id) ? "running"
                : game.ResolveExecutable() is not { } exe || !File.Exists(exe) ? "not-installed"
                : game.NeedsDisc() ? "needs-disc"
                : "installed",
            ["repo"] = game.Repo,
            ["version"] = game.Version,
            ["coverUrl"] = ArtUrl(game, "cover"),
            ["heroUrl"] = ArtUrl(game, "hero"),
            ["iconUrl"] = game.TitleIcon() is { } icon
                ? $"/api/launcher/asset?id={Uri.EscapeDataString(game.Id)}&path={Uri.EscapeDataString(GameManifest.TitleIconPath)}&v={File.GetLastWriteTimeUtc(icon).Ticks}"
                : null,
        };

        // How far the port is (alpha, beta, release), when its catalog says so.
        if (game.ReleaseState is "alpha" or "beta" or "release")
        {
            view["releaseState"] = game.ReleaseState;
        }

        // Why a game cannot start: the executable it names for this system, missing (or "" when it names none).
        if (view["state"] is "not-installed")
        {
            view["missingExecutable"] = game.ResolveExecutable() ?? "";
        }

        foreach (var details in services.GetServices<IGameDetails>())
        {
            try
            {
                details.Describe(game, view);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[games] {details.GetType().Name} failed for {game.Id}: {e.Message}");
            }
        }

        return view;
    }

    /// <summary>Where the client loads a game's artwork from: the https URL, the art route, or nothing.</summary>
    private static string? ArtUrl(GameManifest game, string kind) =>
        game.RemoteImage(kind)
        ?? (game.LocalImage(kind) is { } path
            ? $"/api/launcher/art?id={Uri.EscapeDataString(game.Id)}&kind={kind}&v={File.GetLastWriteTimeUtc(path).Ticks}"
            : null);

    /// <summary>The full command line a game gets, for display and for launching.</summary>
    public IReadOnlyList<string> ArgumentsFor(GameManifest game)
    {
        var effective = options.Effective(game.Id);
        var arguments = new List<string>((game.Arguments ?? []).Select(game.ExpandPlaceholders));
        arguments.AddRange(game.ArgumentsFor(Any360Options.ForMappings(effective)).Select(game.ExpandPlaceholders));
        arguments.AddRange(Any360Options.ArgumentsFor(game, effective));
        foreach (var module in services.GetServices<ILaunchArguments>())
        {
            try
            {
                arguments.AddRange(module.ArgumentsFor(game, effective));
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[games] {module.GetType().Name} failed for {game.Id}: {e.Message}");
            }
        }

        if (effective.TryGetValue("launchArguments", out var extra) && !string.IsNullOrWhiteSpace(extra))
        {
            arguments.AddRange(extra.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        return arguments;
    }

    /// <summary>Activations in progress or finished (one per game at a time).</summary>
    public JobRegistry Jobs { get; } = new();

    /// <summary>
    /// Starts activating a game that needs its disc (see GameManifest.Disc):
    /// the files go to its game folder, the title's metadata next to its
    /// manifest. Null when the job started, otherwise why it could not.
    /// </summary>
    public string? Activate(string id, string? source)
    {
        var game = Find(id);
        if (game is null)
        {
            return CoreText.T.Format("unknownGame", ("id", id));
        }

        if (game.Disc is not { } disc)
        {
            return CoreText.T["noDisc"];
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            return CoreText.T["chooseDiscImage"];
        }

        if (IsRunning(game.Id))
        {
            return CoreText.T["quitFirst"];
        }

        return Jobs.Start(game.Id, "activate", async (progress, cancel) =>
        {
            var done = await DiscInstaller.ActivateAsync(disc, source, game.ResolveGameFolder()!, game.Folder, progress, cancel);
            return CoreText.T.Format("activated", ("title", DiscInstaller.Name(done.Title, game.Title)), ("files", done.Files), ("achievements", done.Achievements));
        });
    }

    /// <summary>Starts a game. Null on success, otherwise why it could not start.</summary>
    public string? Launch(string id)
    {
        var game = Find(id);
        if (game is null)
        {
            return CoreText.T.Format("unknownGame", ("id", id));
        }

        if (IsRunning(game.Id))
        {
            return CoreText.T["alreadyRunning"];
        }

        var executable = game.ResolveExecutable();
        if (executable is null || !File.Exists(executable))
        {
            return CoreText.T["noExecutable"];
        }

        if (game.NeedsDisc())
        {
            return CoreText.T["activateFirst"];
        }

        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = game.ResolveWorkingDirectory(executable),
            UseShellExecute = false,
        };
        foreach (var argument in ArgumentsFor(game))
        {
            start.ArgumentList.Add(argument);
        }

        if (game.TitleIcon() is { } titleIcon)
        {
            start.Environment["ANY360_WINDOW_ICON"] = titleIcon;
        }

        Notify(observer => observer.Starting(game));

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("Process.Start returned null.");
        }
        catch (Exception e)
        {
            return CoreText.T.Format("launchFailed", ("error", e.Message));
        }

        var startedAt = DateTimeOffset.UtcNow;
        _running[game.Id] = process;
        Notify(observer => observer.Started(game));

        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            _running.TryRemove(game.Id, out _);
            Notify(observer => observer.Ended(game, DateTimeOffset.UtcNow - startedAt));
            process.Dispose();
        };

        Console.WriteLine($"[games] Started {game.Id} (pid {process.Id}): {string.Join(' ', start.ArgumentList)}");
        return null;
    }

    private void Notify(Action<ISessionObserver> action)
    {
        foreach (var observer in services.GetServices<ISessionObserver>())
        {
            try
            {
                action(observer);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[games] {observer.GetType().Name} failed: {e.Message}");
            }
        }
    }
}
