using NetVue.Core;

namespace Any360Launcher.Core;

/// <summary>One folder games install into, as the launcher shows it.</summary>
/// <param name="Kind">"launcher" (next to the launcher), "any360" (Any360's own titles folder) or "user" (added by the player).</param>
public sealed record GameFolderView(string Path, string Kind, bool IsDefault, bool Exists, long? FreeBytes, List<string> Games);

/// <summary>install-folders.json: the folders the player added, and the one installs go to by default.</summary>
public sealed record GameFoldersFile(List<string>? Folders, string? Default);

/// <summary>
/// Where games are installed, as Steam's library folders: each folder holds one Any360 title bundle per game
/// (&lt;folder&gt;/&lt;id&gt;: build/, game/, user_data/, any360.game.json; Any360 docs/TITLE_BUNDLE.md).
///
///   - the launcher's folder: <c>Any360Library</c> next to the launcher (the folder it was installed in; the
///     AppImage's own folder), when the launcher can write there. It is the default, as Steam's steamapps;
///   - Any360's titles folder (LauncherPaths.TitlesRoot): always read, the default when the launcher's folder
///     cannot be used (Program Files, a .deb's /usr, the development host);
///   - the folders the player created (install-folders.json in the launcher's data folder).
///
/// A game is where its bundle already is (a build or a game in it); the player picks the folder of a new install.
/// </summary>
public static class GameFolders
{
    /// <summary>The folder name created inside a chosen location, and next to the launcher.</summary>
    public const string LibraryName = "Any360Library";

    private static readonly Lock Gate = new();
    private static Func<string?> _appFolder = () => null;

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string SettingsFile => Path.Combine(LauncherPaths.DataRoot, "install-folders.json");

    /// <summary>
    /// The launcher's own folder (the editions: where they were installed). Not called by the development host:
    /// its games stay in Any360's titles folder.
    /// </summary>
    public static void UseAppFolder(Func<string?> folder) => _appFolder = folder;

    /// <summary>Any360Library next to the launcher, when it can be written; else null.</summary>
    public static string? LauncherLibrary()
    {
        // An AppImage runs from a read-only mount: its library goes beside the .AppImage file.
        var appImage = Environment.GetEnvironmentVariable("APPIMAGE");
        var folder = !string.IsNullOrEmpty(appImage) ? Path.GetDirectoryName(appImage) : _appFolder();
        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        var library = Path.Combine(folder, LibraryName);
        return Writable(library) ? library : null;
    }

    /// <summary>Every install folder, the launcher's and Any360's first, without duplicates.</summary>
    public static List<string> All()
    {
        var folders = new List<string>();
        if (LauncherLibrary() is { } launcher)
        {
            folders.Add(launcher);
        }

        folders.Add(LauncherPaths.TitlesRoot);
        folders.AddRange(Read().Folders ?? []);
        return [.. folders.Select(Normalize).OfType<string>().Distinct(PathComparer)];
    }

    /// <summary>Where a new install goes unless the player picks another folder.</summary>
    public static string Default()
    {
        var saved = Normalize(Read().Default);
        var all = All();
        if (saved is not null && all.Contains(saved, PathComparer) && Directory.Exists(saved))
        {
            return saved;
        }

        return all[0];
    }

    /// <summary>The folder holding this game's bundle (a build or a game in it), or null when it is not installed.</summary>
    public static string? BundleOf(string id) =>
        All().Select(f => Path.Combine(f, id)).FirstOrDefault(Installed);

    /// <summary>A bundle with a build, a game or a manifest (art alone is not an install: the store caches it).</summary>
    public static bool Installed(string bundle) =>
        Directory.Exists(Path.Combine(bundle, "build"))
        || Directory.Exists(Path.Combine(bundle, "game"))
        || File.Exists(Path.Combine(bundle, ManifestFolder.GameManifestFile));

    public static List<GameFolderView> Describe()
    {
        var current = Default();
        var launcher = LauncherLibrary();
        return [.. All().Select(f => new GameFolderView(
            f,
            PathComparer.Equals(f, launcher) ? "launcher" : PathComparer.Equals(f, Normalize(LauncherPaths.TitlesRoot)) ? "any360" : "user",
            PathComparer.Equals(f, current),
            Directory.Exists(f),
            FreeBytes(f),
            [.. GamesIn(f)]))];
    }

    /// <summary>The ids of the games installed in a folder.</summary>
    public static IEnumerable<string> GamesIn(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateDirectories(folder).Where(Installed).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal)
            : [];

    /// <summary>
    /// Adds a folder chosen by the player: used as it is when empty or already a library, else a
    /// <see cref="LibraryName"/> folder is created inside (as Steam's SteamLibrary). Returns the folder, or an
    /// error code: "badPath", "notWritable", "nested".
    /// </summary>
    public static (string? Folder, string? Error) Add(string? chosen)
    {
        if (Normalize(chosen) is not { } path)
        {
            return (null, "badPath");
        }

        var folder = Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any()
            && !string.Equals(Path.GetFileName(path), LibraryName, StringComparison.OrdinalIgnoreCase)
            && !All().Contains(path, PathComparer)
                ? Path.Combine(path, LibraryName)
                : path;

        lock (Gate)
        {
            var all = All();
            if (all.Contains(folder, PathComparer))
            {
                return (folder, null); // already there: just selected
            }

            if (all.Any(f => Inside(folder, f) || Inside(f, folder)))
            {
                return (null, "nested");
            }

            if (!Writable(folder))
            {
                return (null, "notWritable");
            }

            var file = Read();
            Save(file with { Folders = [.. file.Folders ?? [], folder] });
        }

        return (folder, null);
    }

    /// <summary>Makes a listed folder the default. Error code "unknown" when it is not one of them.</summary>
    public static string? SetDefault(string? folder)
    {
        lock (Gate)
        {
            if (Normalize(folder) is not { } path || !All().Contains(path, PathComparer))
            {
                return "unknown";
            }

            Save(Read() with { Default = path });
            return null;
        }
    }

    /// <summary>Forgets a folder the player added (nothing is deleted). Error codes: "unknown", "notEmpty".</summary>
    public static string? Remove(string? folder)
    {
        lock (Gate)
        {
            var file = Read();
            var path = Normalize(folder);
            var folders = file.Folders ?? [];
            if (path is null || !folders.Contains(path, PathComparer))
            {
                return "unknown";
            }

            if (GamesIn(path).Any())
            {
                return "notEmpty";
            }

            Save(new GameFoldersFile([.. folders.Where(f => !PathComparer.Equals(f, path))],
                PathComparer.Equals(file.Default, path) ? null : file.Default));
            return null;
        }
    }

    /// <summary>A listed folder (normalized), else null.</summary>
    public static string? Listed(string? folder) =>
        Normalize(folder) is { } path && All().FirstOrDefault(f => PathComparer.Equals(f, path)) is { } listed ? listed : null;

    public static string? Normalize(string? input)
    {
        var trimmed = input?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool Inside(string path, string folder) =>
        path.Length > folder.Length
        && path.StartsWith(folder, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
        && (path[folder.Length] == Path.DirectorySeparatorChar || path[folder.Length] == Path.AltDirectorySeparatorChar);

    /// <summary>Creates the folder when missing and checks a file can be written in it.</summary>
    private static bool Writable(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".any360-write-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }

    private static long? FreeBytes(string folder)
    {
        try
        {
            return Path.GetPathRoot(folder) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static GameFoldersFile Read()
    {
        try
        {
            return File.Exists(SettingsFile)
                ? NetVueJson.Deserialize<GameFoldersFile>(File.ReadAllText(SettingsFile)) ?? new GameFoldersFile(null, null)
                : new GameFoldersFile(null, null);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[folders] Unreadable {SettingsFile}: {e.Message}");
            return new GameFoldersFile(null, null);
        }
    }

    private static void Save(GameFoldersFile file)
    {
        Directory.CreateDirectory(LauncherPaths.DataRoot);
        File.WriteAllBytes(SettingsFile, NetVueJson.SerializeToUtf8Bytes(file));
    }
}

/// <summary>Moving a game's bundle to another install folder.</summary>
public static class BundleMover
{
    /// <summary>
    /// Moves <paramref name="bundle"/> into <paramref name="folder"/> (same name): a rename on the same drive, else a
    /// copy (progress in bytes) into a staging folder put in place once complete, then the old one deleted. A failed
    /// or cancelled copy leaves the bundle where it was. Returns the new bundle path.
    /// </summary>
    public static string Move(string bundle, string folder, JobProgress progress, string phase, CancellationToken cancel)
    {
        var target = Path.Combine(folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(bundle)));
        if (GameFolders.Installed(target))
        {
            throw new IOException(target);
        }

        // What may be there is the store's cached artwork: the bundle brings its own.
        DiscInstaller.DeleteDirectory(target);
        Directory.CreateDirectory(folder);
        var files = Directory.GetFiles(bundle, "*", SearchOption.AllDirectories);
        progress.Restart(phase, files.Sum(f => new FileInfo(f).Length));
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(bundle)), Path.GetPathRoot(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase))
        {
            Directory.Move(bundle, target);
            progress.Add(progress.Total);
            return target;
        }

        var staging = target + ".moving";
        DiscInstaller.DeleteDirectory(staging);
        try
        {
            var buffer = new byte[1 << 20];
            foreach (var file in files)
            {
                var copy = Path.Combine(staging, Path.GetRelativePath(bundle, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                using var input = File.OpenRead(file);
                using var output = File.Create(copy);
                int read;
                while ((read = input.Read(buffer)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    progress.Add(read);
                }
            }

            Directory.Move(staging, target);
        }
        catch
        {
            DiscInstaller.DeleteDirectory(staging);
            throw;
        }

        DiscInstaller.DeleteDirectory(bundle);
        return target;
    }
}
