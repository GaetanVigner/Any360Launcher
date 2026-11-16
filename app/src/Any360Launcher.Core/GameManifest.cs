using System.Text.Json;

namespace Any360Launcher.Core;

/// <summary>
/// One game's manifest — a JSON file in a library folder, describing how to
/// start an Any360 build. Relative paths are resolved against the manifest's
/// own folder, so a manifest shipped next to a build works wherever it is
/// unpacked. Example (docs/game-manifest.example.json):
///
/// <code>
/// {
///   "id": "crackdown", "title": "Crackdown",
///   "repo": "GaetanVigner/CrackdownRewrite", "version": "0.4.2",
///   "executable": { "windows": "build/crackdown.exe", "linux": "build/crackdown" },
///   "workingDirectory": "build",
///   "arguments": ["--any360_gpu=true"],
///   "options": [ { "key": "fpsLimit", "argument": "--crackdown_frame_rate={value}" } ],
///   "achievementsTotal": 50,
///   "cover": "art/cover.png", "hero": "art/hero.jpg",
///   "saves": "user_data/saves",
///   "titleId": "4D5307DC", "userData": "user_data"
/// }
/// </code>
///
/// "options" is how a game says which launcher options it understands and
/// how to pass them: the launcher never guesses a game's command line. An
/// option the manifest does not map is kept in the store but not passed.
///
/// "executable" may also be a single string, for a manifest that only ships
/// on one OS. "cover" (portrait 2:3) and "hero" (wide ~3.4:1) are images
/// next to the manifest, or https URLs; without them the UI draws a cover.
/// </summary>
public sealed record GameManifest(
    string Id,
    string Title,
    string? Repo,
    string? Version,
    JsonElement Executable,
    string? WorkingDirectory,
    List<string>? Arguments,
    List<ManifestOption>? Options,
    int AchievementsTotal,
    string? Cover = null,
    string? Hero = null,
    string? Saves = null,
    string? TitleId = null,
    string? UserData = null)
{
    /// <summary>Image types the launcher serves as artwork.</summary>
    public static readonly IReadOnlyDictionary<string, string> ImageTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".gif"] = "image/gif",
    };

    /// <summary>The folder the manifest was read from; set by the loader, not the file.</summary>
    public string Folder { get; init; } = "";

    /// <summary>This OS's executable, absolute, or null when the manifest has none for it.</summary>
    public string? ResolveExecutable()
    {
        var path = Executable.ValueKind switch
        {
            JsonValueKind.String => Executable.GetString(),
            JsonValueKind.Object => Executable.TryGetProperty(CurrentOs, out var value) ? value.GetString() : null,
            _ => null,
        };

        return string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(Path.Combine(Folder, path));
    }

    public string ResolveWorkingDirectory(string executable) =>
        WorkingDirectory is { Length: > 0 } dir
            ? Path.GetFullPath(Path.Combine(Folder, dir))
            : Path.GetDirectoryName(executable)!;

    /// <summary>
    /// The extra arguments for <paramref name="effective"/> option values:
    /// one per option this manifest maps, with {value} substituted.
    /// </summary>
    public IEnumerable<string> ArgumentsFor(IReadOnlyDictionary<string, string> effective)
    {
        foreach (var option in Options ?? [])
        {
            if (effective.TryGetValue(option.Key, out var value) && value.Length > 0)
            {
                yield return option.Argument.Replace("{value}", value, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// The game's save folder, absolute ("saves": relative to the manifest's
    /// folder, or absolute; environment variables such as %APPDATA% or $HOME
    /// are expanded), or null when the manifest declares none.
    /// </summary>
    public string? ResolveSaves()
    {
        if (string.IsNullOrWhiteSpace(Saves))
        {
            return null;
        }

        var expanded = Environment.ExpandEnvironmentVariables(Saves);
        if (expanded.StartsWith('~') || expanded.StartsWith("$HOME", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            expanded = home + expanded[(expanded.StartsWith('~') ? 1 : 5)..];
        }

        return Path.GetFullPath(Path.Combine(Folder, expanded));
    }

    /// <summary>"cover" or "hero" as a remote URL (https only), or null.</summary>
    public string? RemoteImage(string kind) =>
        ImageValue(kind) is { } value && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri.ToString()
            : null;

    /// <summary>
    /// "cover" or "hero" as an existing image file inside the manifest's folder,
    /// or null. Paths leaving the folder, URLs and other file types are refused:
    /// the art route must never serve an arbitrary file.
    /// </summary>
    public string? LocalImage(string kind) => ImageValue(kind) is { } value ? LocalAsset(value) : null;

    /// <summary>
    /// An image file of the game's folder (achievement icons, artwork) by its
    /// relative path, or null. Same rule as the artwork: inside the folder,
    /// image types only, existing.
    /// </summary>
    public string? LocalAsset(string relative)
    {
        var value = relative;
        if (string.IsNullOrWhiteSpace(value) || Folder.Length == 0 || value.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        var folder = Path.GetFullPath(Folder);
        var path = Path.GetFullPath(Path.Combine(folder, value));
        var inside = path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        return inside && ImageTypes.ContainsKey(Path.GetExtension(path)) && File.Exists(path) ? path : null;
    }

    private string? ImageValue(string kind) => kind switch
    {
        "cover" => Cover,
        "hero" => Hero,
        _ => null,
    } is { Length: > 0 } value ? value : null;

    private static string CurrentOs =>
        OperatingSystem.IsWindows() ? "windows"
        : OperatingSystem.IsMacOS() ? "macos"
        : OperatingSystem.IsAndroid() ? "android"
        : OperatingSystem.IsIOS() ? "ios"
        : "linux";
}

/// <summary>A launcher option this game accepts, and the argument that carries it ({value} is substituted).</summary>
public sealed record ManifestOption(string Key, string Argument);
