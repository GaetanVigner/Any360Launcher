using Microsoft.Extensions.DependencyInjection;

namespace Playtime;

/// <summary>
/// Playtime: hears every session end from the core, keeps the total and the
/// last session per game (playtime.json in the launcher's data), and adds
/// "playtimeMinutes" and "lastPlayed" to each game the client sees. Client:
/// none of its own: the game page shows playtime as soon as a game has it.
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly PlaytimeStore _store = new();

    public string Name => "Playtime";

    public string ClientEntryScript => "";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ISessionObserver>(_store);
        services.AddSingleton<IGameDetails>(_store);
    }
}

public sealed record PlaytimeEntry(long Seconds, DateTimeOffset? LastPlayed);

public sealed class PlaytimeStore : ISessionObserver, IGameDetails
{
    private static readonly string FilePath = Path.Combine(LauncherPaths.DataRoot, "playtime.json");
    private readonly Lock _gate = new();
    private Dictionary<string, PlaytimeEntry> _entries = Load();

    public void Started(GameManifest game) { }

    public void Ended(GameManifest game, TimeSpan duration)
    {
        lock (_gate)
        {
            var previous = _entries.GetValueOrDefault(game.Id);
            _entries = new Dictionary<string, PlaytimeEntry>(_entries, StringComparer.OrdinalIgnoreCase)
            {
                [game.Id] = new PlaytimeEntry((previous?.Seconds ?? 0) + (long)duration.TotalSeconds, DateTimeOffset.UtcNow),
            };

            var temp = FilePath + ".tmp";
            File.WriteAllBytes(temp, NetVueJson.SerializeToUtf8Bytes(_entries));
            File.Move(temp, FilePath, overwrite: true);
        }
    }

    public void Describe(GameManifest game, IDictionary<string, object?> view)
    {
        PlaytimeEntry? entry;
        lock (_gate)
        {
            entry = _entries.GetValueOrDefault(game.Id);
        }

        view["playtimeMinutes"] = (int)((entry?.Seconds ?? 0) / 60);
        view["lastPlayed"] = entry?.LastPlayed?.ToString("O");
    }

    private static Dictionary<string, PlaytimeEntry> Load()
    {
        try
        {
            if (File.Exists(FilePath)
                && NetVueJson.Deserialize<Dictionary<string, PlaytimeEntry>>(File.ReadAllText(FilePath)) is { } entries)
            {
                return new Dictionary<string, PlaytimeEntry>(entries, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[playtime] Unreadable, starting from zero: {e.Message}");
        }

        return new Dictionary<string, PlaytimeEntry>(StringComparer.OrdinalIgnoreCase);
    }
}
