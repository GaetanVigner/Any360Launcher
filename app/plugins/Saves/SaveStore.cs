namespace Saves;

public sealed record SnapshotInfo(string Name, string Date, string Reason, string Hash, long Size);

public sealed record SyncState(string? LastSyncedHash, string? LastSync, string? LastStatus, string? LastMessage);

public sealed record CloudEntry(string Id, string Hash, string Modified, string Title);

/// <summary>The synced folder's index: which save each game has there. A list: NetVueJson reads lists of records under NativeAOT.</summary>
public sealed record CloudIndex(int Version, List<CloudEntry> Games)
{
    public CloudEntry? Find(string id) => Games.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
}

public sealed record SyncResult(string Status, string Message)
{
    public static SyncResult Disabled { get; } = new("disabled", SavesText.T["sync.disabled"]);
}

/// <summary>
/// A game's saves, kept by the launcher:
///
///   Snapshots — zips of the game's save folder in
///   {data}/saves/{id}/snapshots, taken around each session and before any
///   restore or download, the newest <see cref="Keep"/> kept. A snapshot
///   identical to the previous one is not taken again.
///
///   Sync — the "meta-save": one folder holding every game's latest save
///   (any360-saves.json + {id}.zip). A platform uploads that folder: Steam
///   Auto-Cloud for the Steam edition, or any synced folder (OneDrive,
///   Syncthing…). Three-way, against the last synced hash:
///     only local changed  → upload;  only the folder changed → download;
///     both changed        → keep both: the folder's copy becomes a snapshot
///                           ("conflit"), the local saves win and are uploaded.
///   Nothing is ever lost: anything replaced is snapshotted first.
/// </summary>
public sealed class SaveStore(string dataRoot)
{
    public const int Keep = 20;
    public const string IndexFile = "any360-saves.json";

    private readonly Lock _gate = new();

    private string GameFolder(string id) => Path.Combine(dataRoot, "saves", Safe(id));

    private string SnapshotFolder(string id) => Path.Combine(GameFolder(id), "snapshots");

    // ---- snapshots ------------------------------------------------------

    public List<SnapshotInfo> Snapshots(string id)
    {
        lock (_gate)
        {
            return ReadJson<List<SnapshotInfo>>(Path.Combine(GameFolder(id), "snapshots.json")) ?? [];
        }
    }

    /// <summary>Zips the save folder. Null when there is nothing to save or nothing changed since the last snapshot.</summary>
    public SnapshotInfo? Snapshot(string id, string saveFolder, string reason)
    {
        lock (_gate)
        {
            var hash = SaveArchive.Hash(saveFolder);
            if (hash is null)
            {
                return null;
            }

            var list = Snapshots(id);
            if (list.Count > 0 && list[0].Hash == hash)
            {
                return null;
            }

            return Add(id, SaveArchive.Pack(saveFolder), hash, reason, list);
        }
    }

    /// <summary>Puts a snapshot back, after snapshotting what is there now.</summary>
    public void Restore(string id, string saveFolder, string name)
    {
        lock (_gate)
        {
            var file = Path.Combine(SnapshotFolder(id), Path.GetFileName(name));
            if (!File.Exists(file) || !Snapshots(id).Any(s => s.Name == name))
            {
                throw new FileNotFoundException(SavesText.T.Format("snapshotMissing", ("name", name)));
            }

            Snapshot(id, saveFolder, "avant restauration");
            SaveArchive.Unpack(File.ReadAllBytes(file), saveFolder);
        }
    }

    private SnapshotInfo Add(string id, byte[] zip, string hash, string reason, List<SnapshotInfo> list)
    {
        Directory.CreateDirectory(SnapshotFolder(id));
        var now = DateTimeOffset.UtcNow;
        var name = $"{now:yyyyMMdd-HHmmss-fff}.zip";
        while (list.Any(s => s.Name == name))
        {
            now = now.AddMilliseconds(1);
            name = $"{now:yyyyMMdd-HHmmss-fff}.zip";
        }

        File.WriteAllBytes(Path.Combine(SnapshotFolder(id), name), zip);
        var info = new SnapshotInfo(name, now.ToString("O"), reason, hash, zip.LongLength);
        list.Insert(0, info);

        foreach (var old in list.Skip(Keep).ToList())
        {
            File.Delete(Path.Combine(SnapshotFolder(id), old.Name));
            list.Remove(old);
        }

        WriteJson(Path.Combine(GameFolder(id), "snapshots.json"), list);
        return info;
    }

    // ---- sync -----------------------------------------------------------

    public SyncState State(string id)
    {
        lock (_gate)
        {
            return ReadJson<SyncState>(Path.Combine(GameFolder(id), "sync.json")) ?? new SyncState(null, null, null, null);
        }
    }

    public static CloudIndex ReadIndex(string syncFolder) =>
        ReadJson<CloudIndex>(Path.Combine(syncFolder, IndexFile)) ?? new CloudIndex(1, []);

    public SyncResult Sync(string id, string title, string saveFolder, string? syncFolder)
    {
        if (string.IsNullOrWhiteSpace(syncFolder))
        {
            return SyncResult.Disabled;
        }

        lock (_gate)
        {
            SyncResult result;
            var state = State(id);
            var baseHash = state.LastSyncedHash;
            try
            {
                Directory.CreateDirectory(syncFolder);
                var index = ReadIndex(syncFolder);
                var remote = index.Find(id);
                var zipPath = Path.Combine(syncFolder, Safe(id) + ".zip");
                if (remote is not null && !File.Exists(zipPath))
                {
                    remote = null; // an index entry without its archive is not a save
                }

                var local = SaveArchive.Hash(saveFolder);

                if (local is null && remote is null)
                {
                    result = new SyncResult("unchanged", SavesText.T["sync.none"]);
                }
                else if (local == remote?.Hash)
                {
                    baseHash = local;
                    result = new SyncResult("unchanged", SavesText.T["sync.upToDate"]);
                }
                else if (remote is null || (remote.Hash == baseHash && local is not null))
                {
                    Upload(id, title, saveFolder, local!, syncFolder, zipPath);
                    baseHash = local;
                    result = new SyncResult("uploaded", SavesText.T["sync.uploaded"]);
                }
                else if (local is null || local == baseHash)
                {
                    Snapshot(id, saveFolder, SavesText.T["reason.beforeDownload"]);
                    SaveArchive.Unpack(File.ReadAllBytes(zipPath), saveFolder);
                    baseHash = remote.Hash;
                    result = new SyncResult("downloaded", SavesText.T.Format("sync.downloaded", ("date", remote.Modified)));
                }
                else
                {
                    // Both sides changed since the last sync: keep both.
                    var list = Snapshots(id);
                    Add(id, File.ReadAllBytes(zipPath), remote.Hash, SavesText.T["reason.conflict"], list);
                    Upload(id, title, saveFolder, local, syncFolder, zipPath);
                    baseHash = local;
                    result = new SyncResult("conflict", SavesText.T["sync.conflict"]);
                }
            }
            catch (Exception e)
            {
                result = new SyncResult("error", SavesText.T.Format("sync.error", ("error", e.Message)));
            }

            WriteJson(Path.Combine(GameFolder(id), "sync.json"), new SyncState(baseHash, DateTimeOffset.UtcNow.ToString("O"), result.Status, result.Message));
            return result;
        }
    }

    private static void Upload(string id, string title, string saveFolder, string hash, string syncFolder, string zipPath)
    {
        WriteBytes(zipPath, SaveArchive.Pack(saveFolder));
        var games = ReadIndex(syncFolder).Games
            .Where(g => !string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase))
            .Append(new CloudEntry(id, hash, DateTimeOffset.UtcNow.ToString("O"), title))
            .OrderBy(g => g.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        WriteJson(Path.Combine(syncFolder, IndexFile), new CloudIndex(1, games));
    }

    // ---- files ----------------------------------------------------------

    /// <summary>A game id as a file name: anything but letters, digits, '-', '_' and '.' becomes '_'.</summary>
    public static string Safe(string id)
    {
        var chars = id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_').ToArray();
        var name = new string(chars).Trim('.');
        return name.Length == 0 ? "_" : name;
    }

    private static T? ReadJson<T>(string path)
    {
        try
        {
            return File.Exists(path) ? NetVueJson.Deserialize<T>(File.ReadAllText(path)) : default;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[saves] Unreadable {path}: {e.Message}");
            return default;
        }
    }

    private static void WriteJson<T>(string path, T value) => WriteBytes(path, NetVueJson.SerializeToUtf8Bytes(value));

    /// <summary>Write then rename: a synced folder never sees a half-written file.</summary>
    private static void WriteBytes(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }
}
