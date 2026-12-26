using System.Globalization;

namespace Any360Launcher.Core;

/// <summary>
/// Launcher options every Any360 build understands, whatever the title:
/// Any360's own <c>--any360_*</c> settings, defined once in Any360 and the
/// same for every game it runs. They are passed for every game without a
/// manifest mapping (a manifest that maps the same key itself wins), and only
/// when switched on, so a build older than the setting is never handed it
/// unless the player asks for it. (An older build that is handed one anyway
/// ignores it: Any360's command line keeps unknown --name=value flags aside.)
/// </summary>
public static class Any360Options
{
    /// <summary>The options, and the argument each passes when it is "true".</summary>
    public static readonly IReadOnlyList<ManifestOption> Switches =
    [
        // Any360's frame counter, drawn over the game's picture (frame rate,
        // frame time, median and 10% / 1% lows, GPU time).
        new("fpsOverlay", "--any360_fps_overlay=true"),

        // FSR 1 (AMD EASU + RCAS) when the window is larger than the game's
        // frame, instead of the linear blit. Off by default: +0.1 ms a frame on
        // a discrete GPU, several ms on a small integrated one.
        new("fsr", "--any360_upscale=fsr1"),

        // The game's own 2x anti-aliasing drawn as one sample: faster on a small
        // GPU, edges no longer smoothed. Apart from "msaa", which adds samples.
        new("guestMsaaOneSample", "--any360_guest_msaa_one_sample=on"),
    ];

    /// <summary>
    /// Values passed only while their switch is on and they are set
    /// (unset: Any360's own default), with {value} replaced.
    /// </summary>
    public static readonly IReadOnlyList<(string Switch, ManifestOption Option)> Values =
    [
        // FSR's sharpening in stops: 0 sharpest; Any360's default 0.2.
        ("fsr", new("fsrSharpness", "--any360_fsr_sharpness={value}")),
    ];

    /// <summary>
    /// The console's languages a game can be given (gameLanguage: Any360's
    /// --any360_language, XC_LANGUAGE ids), by their own names. English, 1, is
    /// Any360's default: it is never passed, so an older build is never handed it.
    /// </summary>
    public static readonly IReadOnlyList<(string Id, string Name)> GameLanguages =
    [
        ("1", "English"), ("4", "Français"), ("5", "Español"), ("3", "Deutsch"), ("6", "Italiano"),
        ("9", "Português"), ("11", "Polski"), ("12", "Русский"), ("2", "日本語"), ("7", "한국어"),
        ("10", "简体中文"), ("8", "繁體中文"),
    ];

    public const string EnglishGameLanguage = "1";

    /// <summary>"fpsLimit" left to each game, the default ("0": no limit). Any360's own value for the title's rate.</summary>
    public const string DefaultFrameRate = "-1";

    /// <summary>What a port with its own frame rate argument is given for <see cref="DefaultFrameRate"/>, which it may not know.</summary>
    public const string MappedDefaultFrameRate = "60";

    /// <summary>True when the frame rate limit reaches the game: by its own argument, or by Any360's.</summary>
    public static bool LimitsFrameRate(GameManifest game) =>
        game.Options?.Any(o => o.Key == "fpsLimit") == true || game.Supports(GameFeatures.FrameRate);

    /// <summary>The values a manifest's own mappings get: the launcher's "default" frame rate as one every port knows.</summary>
    public static IReadOnlyDictionary<string, string> ForMappings(IReadOnlyDictionary<string, string> effective) =>
        effective.GetValueOrDefault("fpsLimit") == DefaultFrameRate
            ? new Dictionary<string, string>(effective) { ["fpsLimit"] = MappedDefaultFrameRate }
            : effective;

    /// <summary>The arguments the switches on in <paramref name="effective"/> add for <paramref name="game"/>.</summary>
    public static IEnumerable<string> ArgumentsFor(GameManifest game, IReadOnlyDictionary<string, string> effective)
    {
        bool Mapped(string key) => game.Options?.Any(o => o.Key == key) == true;
        bool On(string key) => effective.TryGetValue(key, out var value) && value == "true";

        if (!Mapped("gameLanguage") && game.Supports(GameFeatures.GameLanguage) &&
            effective.TryGetValue("gameLanguage", out var language) &&
            language != EnglishGameLanguage && GameLanguages.Any(l => l.Id == language))
        {
            yield return "--any360_language=" + language;
        }

        // The game's own rate passes nothing: a 30 FPS game stays at 30 unless the player asks otherwise.
        if (!Mapped("fpsLimit") && game.Supports(GameFeatures.FrameRate) &&
            effective.TryGetValue("fpsLimit", out var limit) &&
            int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out var rate))
        {
            yield return "--any360_frame_rate=" + rate.ToString(CultureInfo.InvariantCulture);
        }

        foreach (var option in Switches)
        {
            if (Mapped(option.Key) || !On(option.Key) || !game.Supports(option.Key))
            {
                continue;
            }

            yield return option.Argument;

            foreach (var (_, valued) in Values.Where(v => v.Switch == option.Key))
            {
                if (!Mapped(valued.Key) && effective.TryGetValue(valued.Key, out var value) && value.Length > 0)
                {
                    yield return valued.Argument.Replace("{value}", value, StringComparison.Ordinal);
                }
            }
        }
    }
}
