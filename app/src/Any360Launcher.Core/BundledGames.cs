using NetVue.Core;

namespace Any360Launcher.Core;

/// <summary>
/// Manifests read from a folder: <c>*.json</c>, recursively, relative paths
/// resolved against each manifest's own folder. A broken file is reported and
/// skipped, never fatal. Used by the core for the games bundled with the app,
/// and by modules for their own folders.
/// </summary>
public static class ManifestFolder
{
    public static IEnumerable<GameManifest> Read(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).SelectMany(ReadFile)
            : [];

    /// <summary>One manifest file: the game, or nothing when it is broken or lacks an id or title.</summary>
    public static IEnumerable<GameManifest> ReadFile(string file)
    {
        GameManifest? manifest = null;
        try
        {
            manifest = NetVueJson.Deserialize<GameManifest>(File.ReadAllText(file));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[games] Skipping '{file}': {e.Message}");
        }

        return manifest is { Id.Length: > 0, Title.Length: > 0 }
            ? [manifest with { Folder = Path.GetDirectoryName(Path.GetFullPath(file))! }]
            : [];
    }

    /// <summary>The file name a game ships its manifest under, in its own folder.</summary>
    public const string GameManifestFile = "any360.game.json";

    /// <summary>
    /// A folder the user added: a game's install folder (its any360.game.json,
    /// at most <paramref name="depth"/> folders down, e.g. "Crackdown/build/"),
    /// or a folder of games each in its own sub-folder. Unlike <see cref="Read"/>,
    /// other JSON files are ignored: a game's folder is full of them.
    /// </summary>
    public static IEnumerable<GameManifest> Scan(string folder, int depth = 3)
    {
        var files = new List<string>();
        if (Directory.Exists(folder))
        {
            Collect(folder, depth);
        }

        return files.SelectMany(ReadFile);

        void Collect(string current, int remaining)
        {
            try
            {
                var manifest = Path.Combine(current, GameManifestFile);
                if (File.Exists(manifest))
                {
                    files.Add(manifest);
                    return; // a game's own sub-folders hold no other game
                }

                if (remaining > 0)
                {
                    foreach (var child in Directory.EnumerateDirectories(current))
                    {
                        Collect(child, remaining - 1);
                    }
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                // An unreadable sub-folder hides only what is under it.
            }
        }
    }
}

/// <summary>
/// The games shipped with the launcher itself: <c>games/</c> next to it. Empty
/// for the open launcher; the one game of a standalone edition. Either a
/// manifest file (games/&lt;id&gt;.json) or a whole title bundle
/// (games/&lt;id&gt;/any360.game.json with its build/, game/… beside it: only
/// that file is read, never the game's own JSON files).
/// </summary>
public sealed class BundledGameSource(Func<string> contentRoot) : IGameSource
{
    // Asked each time: under Tauri the folder is the one the shell passes to
    // netvue_start, which is only known once the engine has started (and on
    // Android it is not the process's base directory).
    public IEnumerable<GameManifest> Load()
    {
        var folder = Path.Combine(contentRoot(), "games");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.json", SearchOption.TopDirectoryOnly).SelectMany(ManifestFolder.ReadFile)
            .Concat(Directory.EnumerateDirectories(folder).SelectMany(d => ManifestFolder.Scan(d, depth: 1)))
            .ToList();
    }
}
