using NetVue.Core;

namespace Any360Launcher.Core;

/// <summary>edition.json: what makes an edition differ besides its modules.</summary>
public sealed record EditionFile(string? Name, Dictionary<string, string>? Defaults);

/// <summary>
/// The edition's own settings, from <c>edition.json</c> next to the app
/// (optional). Today: its name and its default option values — the Steam
/// edition sets the saves sync folder to the one Steam Auto-Cloud uploads.
/// Values may use {data} for the launcher's data folder.
///
/// Read lazily: under Tauri the app folder is only known once the engine has
/// started (see BundledGameSource).
/// </summary>
public sealed class Edition(Func<string> contentRoot)
{
    public const string FileName = "edition.json";

    private (string Path, DateTime Stamp, EditionFile File)? _cache;

    public string Name => Read().Name is { Length: > 0 } name ? name : "Open";

    public IReadOnlyDictionary<string, string> Defaults =>
        (Read().Defaults ?? []).ToDictionary(p => p.Key, p => Expand(p.Value), StringComparer.Ordinal);

    /// <summary>{data} → the launcher's data folder.</summary>
    public static string Expand(string value) => value.Replace("{data}", LauncherPaths.DataRoot, StringComparison.Ordinal);

    private EditionFile Read()
    {
        var path = Path.Combine(contentRoot(), FileName);
        try
        {
            if (!File.Exists(path))
            {
                return new EditionFile(null, null);
            }

            var stamp = File.GetLastWriteTimeUtc(path);
            if (_cache is { } cache && cache.Path == path && cache.Stamp == stamp)
            {
                return cache.File;
            }

            var file = NetVueJson.Deserialize<EditionFile>(File.ReadAllText(path)) ?? new EditionFile(null, null);
            _cache = (path, stamp, file);
            return file;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[edition] Unreadable {path}: {e.Message}");
            return new EditionFile(null, null);
        }
    }
}

/// <summary>Where the launcher runs, as the client needs to know it.</summary>
/// <summary>Where the launcher runs, and its language (Localization.Current: the client renders in it).</summary>
public sealed record LauncherEnvironment(string Edition, string Os, bool Steam, bool Tv, string Locale = Localization.Default, string SystemLocale = Localization.Default, string Version = "0.0.0");

public static class EnvironmentProbe
{
    /// <summary>
    /// Steam: started by the Steam client (it sets SteamAppId / SteamClientLaunch).
    /// TV: a Steam Deck or Steam's Big Picture / game mode (SteamDeck,
    /// SteamTenfoot, SteamGamepadUI), where the launcher should open in its own
    /// Big Picture.
    /// </summary>
    public static LauncherEnvironment Describe(Edition edition, Func<string, string?>? variable = null)
    {
        variable ??= Environment.GetEnvironmentVariable;
        bool Set(string name) => variable(name) is { Length: > 0 } value && value != "0";

        return new LauncherEnvironment(
            edition.Name,
            OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : OperatingSystem.IsAndroid() ? "android" : OperatingSystem.IsIOS() ? "ios" : "linux",
            Steam: Set("SteamAppId") || Set("SteamClientLaunch"),
            Tv: Set("SteamDeck") || Set("SteamTenfoot") || Set("SteamGamepadUI"),
            Locale: Localization.Current,
            SystemLocale: Localization.System,
            Version: LauncherVersion.Text);
    }
}
