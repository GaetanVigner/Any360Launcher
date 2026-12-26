using NetVue.Core;

namespace Any360Launcher.Core;

public sealed record OptionsFile(Dictionary<string, string> Global, Dictionary<string, Dictionary<string, string>> Games);

/// <summary>
/// The launcher's options: one global set, and per game only what that game
/// overrides. A game runs with <c>override ?? global</c> for every key — the
/// rule the options window shows ("Global" / "Personnalisé").
///
/// Schema-free on purpose (string keys and values): which options exist is
/// decided by the client and the game manifests (see GameManifest.Options),
/// not hard-coded here, so a module or a new Any360 version adds options
/// without a core change. Saved as JSON in the launcher's data folder.
///
/// Global values sit on top of defaults: the built-in ones, then the
/// machine's (DeviceDefaults: a Steam Deck), then the edition's
/// (edition.json). Only what the user changed is saved, so a new
/// default reaches existing installs, and removing a global value goes back
/// to the default.
/// </summary>
public sealed class OptionsStore(
    Func<IReadOnlyDictionary<string, string>>? editionDefaults = null,
    IReadOnlyDictionary<string, string>? deviceDefaults = null)
{
    public static readonly IReadOnlyDictionary<string, string> BuiltInDefaults = new Dictionary<string, string>
    {
        ["fpsLimit"] = Any360Options.DefaultFrameRate,
        ["scale"] = "2",
        ["msaa"] = "4",
        ["vsync"] = "true",
        ["fpsOverlay"] = "false",
        ["fsr"] = "false",
        ["guestMsaaOneSample"] = "false",
        ["gameLanguage"] = Any360Options.EnglishGameLanguage,
    };

    private readonly Lock _gate = new();
    private OptionsFile _file = Load();

    /// <summary>Global values (defaults included) and every game's overrides.</summary>
    public OptionsFile Snapshot()
    {
        lock (_gate)
        {
            return new OptionsFile(Global(), _file.Games);
        }
    }

    private Dictionary<string, string> Global()
    {
        var global = new Dictionary<string, string>(BuiltInDefaults, StringComparer.Ordinal);
        foreach (var (key, value) in deviceDefaults ?? new Dictionary<string, string>())
        {
            global[key] = value;
        }

        try
        {
            foreach (var (key, value) in editionDefaults?.Invoke() ?? new Dictionary<string, string>())
            {
                global[key] = value;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[options] Edition defaults unavailable: {e.Message}");
        }

        foreach (var (key, value) in _file.Global)
        {
            global[key] = value;
        }

        return global;
    }

    /// <summary>What a game runs with: global values with its overrides on top.</summary>
    public IReadOnlyDictionary<string, string> Effective(string gameId)
    {
        lock (_gate)
        {
            var effective = Global();
            if (_file.Games.TryGetValue(gameId, out var overrides))
            {
                foreach (var (key, value) in overrides)
                {
                    effective[key] = value;
                }
            }

            return effective;
        }
    }

    /// <summary>Sets a global value (gameId null) or a game's override; null goes back to the default / the global value.</summary>
    public void Set(string? gameId, string key, string? value)
    {
        lock (_gate)
        {
            var global = new Dictionary<string, string>(_file.Global, StringComparer.Ordinal);
            var games = _file.Games.ToDictionary(p => p.Key, p => new Dictionary<string, string>(p.Value, StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
            var target = gameId is null ? global : games.TryGetValue(gameId, out var existing) ? existing : games[gameId] = new(StringComparer.Ordinal);

            if (value is null)
            {
                target.Remove(key);
            }
            else
            {
                target[key] = value;
            }

            _file = new OptionsFile(global, games);
            Save();
        }
    }

    private void Save()
    {
        try
        {
            var temp = LauncherPaths.OptionsFile + ".tmp";
            File.WriteAllBytes(temp, NetVueJson.SerializeToUtf8Bytes(_file));
            File.Move(temp, LauncherPaths.OptionsFile, overwrite: true);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[options] Could not save: {e.Message}");
        }
    }

    private static OptionsFile Load()
    {
        try
        {
            if (File.Exists(LauncherPaths.OptionsFile)
                && NetVueJson.Deserialize<OptionsFile>(File.ReadAllText(LauncherPaths.OptionsFile)) is { } file)
            {
                // A file written by hand may leave out a section: it reads as empty, not null.
                return new OptionsFile(file.Global ?? [], file.Games ?? []);
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[options] Unreadable, using defaults: {e.Message}");
        }

        return new OptionsFile([], []);
    }
}
