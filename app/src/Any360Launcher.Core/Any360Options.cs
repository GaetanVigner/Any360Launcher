namespace Any360Launcher.Core;

/// <summary>
/// Launcher options every Any360 build understands, whatever the title:
/// Any360's own <c>--any360_*</c> settings, defined once in Any360 and the
/// same for every game it runs. They are passed for every game without a
/// manifest mapping (a manifest that maps the same key itself wins), and only
/// when switched on, so a build older than the setting is never handed it
/// unless the player asks for it.
/// </summary>
public static class Any360Options
{
    /// <summary>The options, and the argument each passes when it is "true".</summary>
    public static readonly IReadOnlyList<ManifestOption> Switches =
    [
        // Any360's frame counter, drawn over the game's picture (frame rate,
        // frame time, median and 10% / 1% lows, GPU time).
        new("fpsOverlay", "--any360_fps_overlay=true"),
    ];

    /// <summary>The arguments the switches on in <paramref name="effective"/> add for <paramref name="game"/>.</summary>
    public static IEnumerable<string> ArgumentsFor(GameManifest game, IReadOnlyDictionary<string, string> effective)
    {
        foreach (var option in Switches)
        {
            if (game.Options?.Any(o => o.Key == option.Key) == true)
            {
                continue;
            }

            if (effective.TryGetValue(option.Key, out var value) && value == "true")
            {
                yield return option.Argument;
            }
        }
    }
}
