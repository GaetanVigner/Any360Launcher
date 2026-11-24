using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Controls;

/// <summary>
/// Controls: the player's button layouts. The client's remap page (Options › Contrôles, full screen in Big Picture)
/// saves them as the "inputBindings" option, Any360's bindings file as text (Any360 docs/GLYPHS.md section 2: profile
/// "gamepad" shared, "player1" to "player4" a split-screen player's own). At launch this module writes the game's
/// effective value to &lt;launcher data&gt;/bindings/&lt;id&gt;.json and passes it with --any360_input_bindings.
/// Nothing is passed while no layout is set, or when the layouts move nothing (an empty profiles object). The keyboard
/// and mouse player ("keyboardPlayer": 1 to 4, 0 none) is passed as --any360_keyboard_player.
/// </summary>
public sealed class PluginModule : IAppModule
{
    public string Name => "Controls";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<ILaunchArguments>(new ControlsArguments());

    public void UseServices(IServiceProvider services)
    {
    }

    public void MapApi(IPluginApiBuilder api)
    {
    }
}

public sealed class ControlsArguments(Func<string>? folder = null) : ILaunchArguments
{
    /// <summary>The option the remap page saves.</summary>
    public const string OptionKey = "inputBindings";

    /// <summary>Any360's setting for the file.</summary>
    public const string Argument = "--any360_input_bindings=";

    /// <summary>The option of the keyboard and mouse player, and Any360's setting for it.</summary>
    public const string KeyboardPlayerKey = "keyboardPlayer";

    public const string KeyboardPlayerArgument = "--any360_keyboard_player=";

    /// <summary>Where the files are written: the launcher's data folder.</summary>
    public string Folder => folder?.Invoke() ?? Path.Combine(LauncherPaths.DataRoot, "bindings");

    public string FileFor(GameManifest game) =>
        Path.Combine(Folder, string.Concat(game.Id.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".json");

    public IEnumerable<string> ArgumentsFor(GameManifest game, IReadOnlyDictionary<string, string> effective)
    {
        var arguments = new List<string>(BindingsArgument(game, effective));
        if (effective.TryGetValue(KeyboardPlayerKey, out var player) && player is "0" or "1" or "2" or "3" or "4"
            && game.Options?.Any(o => o.Key == KeyboardPlayerKey) != true)
        {
            arguments.Add(KeyboardPlayerArgument + player);
        }

        return arguments;
    }

    private IEnumerable<string> BindingsArgument(GameManifest game, IReadOnlyDictionary<string, string> effective)
    {
        // A manifest that maps the option itself wins (as for Any360's switches).
        if (game.Options?.Any(o => o.Key == OptionKey) == true
            || !effective.TryGetValue(OptionKey, out var json) || !MovesSomething(json))
        {
            return [];
        }

        var path = FileFor(game);
        Directory.CreateDirectory(Folder);
        if (!File.Exists(path) || File.ReadAllText(path) != json)
        {
            File.WriteAllText(path, json);
        }

        return [Argument + path];
    }

    /// <summary>A bindings document (version 1) with at least one profile: else the game runs as it is.</summary>
    public static bool MovesSomething(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Number && version.GetInt32() == 1
                && root.TryGetProperty("profiles", out var profiles) && profiles.ValueKind == JsonValueKind.Object
                && profiles.EnumerateObject().Any();
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("[controls] Unreadable inputBindings option: not passed.");
            return false;
        }
    }
}
