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
///   "titleId": "4D5307DC", "userData": "user_data",
///   "disc": { "xexSha256": "7AAA…", "xexSize": 14270464, "folder": "game" },
///   "dlc": [ { "contentId": "E4DDBC10…", "name": "Four-Play Pack" },
///            { "contentId": "AA10729E…", "name": "Free-For-All Pack", "requiresTitleUpdate": true } ]
/// }
/// </code>
///
/// "options" is how a game says which launcher options it understands and
/// how to pass them: the launcher never guesses a game's command line. An
/// option the manifest does not map is kept in the store but not passed,
/// except Any360's own switches (Any360Options: --any360_fps_overlay,
/// --any360_upscale=fsr1), passed to every game when switched on; a build
/// older than one ignores it.
///
/// "executable" may also be a single string, for a manifest that only ships
/// on one OS. "cover" (portrait 2:3) and "hero" (wide ~3.4:1) are images
/// next to the manifest, or https URLs; without them the UI draws a cover.
///
/// "disc" says the game files come from the player's disc: until its folder
/// holds default.xex the game is "needs-disc" and the launcher offers to
/// activate it (DiscInstaller) instead of starting it.
///
/// "releaseState" (alpha, beta or release) is how far the port is, from the
/// Any360 catalog the Store installed it from; the library shows it as a badge. Arguments and option
/// arguments may use {game} (that folder), {userData} and {folder} (the
/// manifest's folder), resolved at launch, so an unpacked game can move.
///
/// "dlc" lists the title's known add-on packs (Marketplace content) for the Content module: their names, and the
/// packs this port cannot use. Optional: any Marketplace package of the title can be added without it.
///
/// "features" lists the launcher features this build of the port supports (GameFeatures: fpsOverlay, fsr,
/// gameLanguage, content, guestMsaaOneSample, frameRate), from the catalog: the launcher offers and passes only those. Absent
/// (a game added by hand, a manifest written before it): every feature but those that must be listed.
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
    string? UserData = null,
    DiscSpec? Disc = null,
    string? ReleaseState = null,
    List<DlcSpec>? Dlc = null,
    List<string>? Features = null)
{
    /// <summary>True when this build supports <paramref name="feature"/> (GameFeatures); without a "features" list, every one but GameFeatures.MustBeListed.</summary>
    public bool Supports(string feature) =>
        Features?.Contains(feature, StringComparer.OrdinalIgnoreCase)
        ?? !GameFeatures.MustBeListed.Contains(feature, StringComparer.OrdinalIgnoreCase);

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

    /// <summary>Where the disc's files are (absolute), or null when the game needs no disc.</summary>
    public string? ResolveGameFolder() =>
        Disc is null ? null : Path.GetFullPath(Path.Combine(Folder, Disc.Folder is { Length: > 0 } f ? f : DiscSpec.DefaultFolder));

    /// <summary>True while a game that needs a disc has not been activated with it.</summary>
    public bool NeedsDisc() => ResolveGameFolder() is { } game && !DiscSpec.HoldsEntryXex(game);

    /// <summary>"userData" resolved against the manifest's folder, or null.</summary>
    public string? ResolveUserData() =>
        string.IsNullOrWhiteSpace(UserData) ? null : Path.GetFullPath(Path.Combine(Folder, Environment.ExpandEnvironmentVariables(UserData)));

    /// <summary>
    /// Where the running port keeps its user data (saves, achievements, Any360's screenshots and captures): the
    /// manifest's "userData", else its --user_data_root argument (placeholders resolved as at launch), else the
    /// ReXGlue runtime's own default, &lt;user folder&gt;/&lt;executable name&gt;: the first of
    /// <see cref="RuntimeUserFolders"/> that holds it, the first one when none does yet. <paramref name="userFolder"/>
    /// replaces those folders (tests). Null without any.
    /// </summary>
    public string? ResolveTitleUserData(Func<string>? userFolder = null)
    {
        if (ResolveUserData() is { } explicitFolder)
        {
            return explicitFolder;
        }

        const string flag = "--user_data_root=";
        if (Arguments?.FirstOrDefault(a => a.StartsWith(flag, StringComparison.Ordinal)) is { } argument)
        {
            return Path.GetFullPath(Path.Combine(Folder, ExpandPlaceholders(argument[flag.Length..].Trim('"'))));
        }

        if (ResolveExecutable() is not { } exe)
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(exe);
        var candidates = (userFolder is null ? RuntimeUserFolders() : [userFolder()])
            .Where(f => f.Length > 0)
            .Select(f => Path.Combine(f, name))
            .ToList();
        return candidates.FirstOrDefault(Directory.Exists) ?? candidates.FirstOrDefault();
    }

    /// <summary>
    /// The folders ReXGlue runtimes put a title's user data in when none is given (rex::filesystem::GetUserFolder),
    /// most likely first. Windows: Documents (ReXGlue 0.10), then the local application data folder (later SDKs, as
    /// The Simpsons Game's in-tree one, moved there). Elsewhere: $XDG_DATA_HOME, else ~/.local/share.
    /// </summary>
    public static IReadOnlyList<string> RuntimeUserFolders()
    {
        if (OperatingSystem.IsWindows())
        {
            return [Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)];
        }

        if (Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } xdg)
        {
            return [xdg];
        }

        var home = Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } h ? h : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 0 ? [Path.Combine(home, ".local", "share")] : [];
    }

    /// <summary>An image file of the title's user data (its screenshots) by its relative path, or null (see <see cref="ImageInside"/>).</summary>
    public string? UserDataImage(string relative, Func<string>? userFolder = null) =>
        ResolveTitleUserData(userFolder) is { } root ? ImageInside(root, relative) : null;

    /// <summary>{folder}, {game} and {userData} replaced by this game's absolute paths (those it has).</summary>
    public string ExpandPlaceholders(string value)
    {
        if (!value.Contains('{'))
        {
            return value;
        }

        value = value.Replace("{folder}", Path.GetFullPath(Folder.Length > 0 ? Folder : "."), StringComparison.Ordinal);
        if (ResolveGameFolder() is { } game)
        {
            value = value.Replace("{game}", game, StringComparison.Ordinal);
        }

        if (ResolveUserData() is { } userData)
        {
            value = value.Replace("{userData}", userData, StringComparison.Ordinal);
        }

        return value;
    }

    public string ResolveWorkingDirectory(string executable) =>
        WorkingDirectory is { Length: > 0 } dir
            ? Path.GetFullPath(Path.Combine(Folder, dir))
            : Path.GetDirectoryName(executable)!;

    /// <summary>
    /// The extra arguments for <paramref name="effective"/> option values: for
    /// each option this manifest maps, its argument with {value} substituted,
    /// then the arguments it adds for that value.
    /// </summary>
    public IEnumerable<string> ArgumentsFor(IReadOnlyDictionary<string, string> effective)
    {
        foreach (var option in Options ?? [])
        {
            if (effective.TryGetValue(option.Key, out var value) && value.Length > 0)
            {
                foreach (var argument in option.ArgumentsFor(value))
                {
                    yield return argument;
                }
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
    public string? LocalAsset(string relative) => Folder.Length == 0 ? null : ImageInside(Folder, relative);

    /// <summary>Where the title image read from the player's disc sits in the bundle (Any360 docs/TITLE_BUNDLE.md).</summary>
    public const string TitleIconPath = "icons/title.png";

    /// <summary>
    /// The game's own icon, read from the player's disc when it was activated (SpaExtractor), or null: never shipped
    /// with a port or the catalog.
    /// </summary>
    public string? TitleIcon() => LocalAsset(TitleIconPath);

    /// <summary>
    /// An existing image file under <paramref name="root"/> by its relative path, or null: paths leaving the folder,
    /// URLs and other file types are refused (the image routes must never serve an arbitrary file).
    /// </summary>
    public static string? ImageInside(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || root.Length == 0 || relative.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        var folder = Path.GetFullPath(root);
        var path = Path.GetFullPath(Path.Combine(folder, relative));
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

/// <summary>
/// A launcher option this game accepts: <paramref name="Argument"/> carries its value ({value} is substituted; empty:
/// none), and <paramref name="Values"/> adds arguments for given values (for example "0", unlimited:
/// ["--any360_gpu_vblank_hz=1000"]). Two options are equal when their key, argument and per-value arguments are.
/// </summary>
public sealed record ManifestOption(string Key, string Argument, Dictionary<string, List<string>>? Values = null)
{
    /// <summary>The arguments for <paramref name="value"/>: the substituted argument, then the value's own.</summary>
    public IEnumerable<string> ArgumentsFor(string value)
    {
        if (Argument.Length > 0)
        {
            yield return Argument.Replace("{value}", value, StringComparison.Ordinal);
        }

        if (Values is not null && Values.TryGetValue(value, out var extra))
        {
            foreach (var argument in extra)
            {
                yield return argument;
            }
        }
    }

    public bool Equals(ManifestOption? other) =>
        other is not null && Key == other.Key && Argument == other.Argument
        && (Values?.Count ?? 0) == (other.Values?.Count ?? 0)
        && (Values ?? []).All(v => other.Values!.TryGetValue(v.Key, out var o) && v.Value.SequenceEqual(o));

    public override int GetHashCode() => HashCode.Combine(Key, Argument, Values?.Count ?? 0);
}

/// <summary>
/// A known add-on pack (Marketplace content) of a title, in a game manifest and in the store's catalog ("dlc").
/// <paramref name="ContentId"/> is the package's content ID: the SHA-1 of its signed header, which holds the top hash
/// of the package's hash tree, so it names one exact package. <paramref name="RequiresTitleUpdate"/>: the pack only
/// works on a title update (its code is in the update) and this port does not run one, so it is refused.
/// </summary>
public sealed record DlcSpec(string ContentId, string Name, bool RequiresTitleUpdate = false);
