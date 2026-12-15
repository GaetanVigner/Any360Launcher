using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Saves;

/// <summary>
/// A save folder as one value: its hash (what changed?) and a zip of it (a
/// snapshot, or the copy sent to the cloud folder). Both depend only on the
/// files' relative paths and contents — not on dates — so the same saves give
/// the same hash and the same zip on every device.
/// </summary>
public static partial class SaveArchive
{
    private static readonly DateTimeOffset FixedTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// What, in a title's user data, is not saves, when the save folder is the user data folder itself: the console's
    /// add-on packs (Marketplace content under the zero XUID, which the Content module installs: hundreds of MB the
    /// player adds once, never a save; saves of a zero-XUID profile beside them stay saves) and the screenshots. They
    /// are never archived, hashed, synced, or removed or replaced by a restore.
    /// </summary>
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^(0000000000000000/[0-9A-Fa-f]{8}/(00000002|Headers/00000002|\.install-[^/]+|\.previous-[^/]+|\.remove-[^/]+)|screenshots)(/|$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex NotSaves();

    /// <summary>True for a path (relative, '/') that belongs to the saves.</summary>
    public static bool IsSave(string relative) => !NotSaves().IsMatch(relative);

    /// <summary>The folder's save files, relative paths with '/', in a stable order (<see cref="NotSaves"/> left out).</summary>
    public static List<(string Relative, string Full)> Files(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(full => (Relative: Path.GetRelativePath(folder, full).Replace('\\', '/'), Full: full))
            .Where(f => IsSave(f.Relative))
            .OrderBy(f => f.Relative, StringComparer.Ordinal)];
    }

    /// <summary>SHA-256 of the folder's content, or null when there are no saves.</summary>
    public static string? Hash(string folder)
    {
        var files = Files(folder);
        if (files.Count == 0)
        {
            return null;
        }

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (relative, full) in files)
        {
            var bytes = File.ReadAllBytes(full);
            sha.AppendData(Encoding.UTF8.GetBytes(relative));
            sha.AppendData(BitConverter.GetBytes((long)bytes.Length));
            sha.AppendData(bytes);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    public static byte[] Pack(string folder)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (relative, full) in Files(folder))
            {
                var entry = zip.CreateEntry(relative, CompressionLevel.Optimal);
                entry.LastWriteTime = FixedTime;
                using var target = entry.Open();
                using var source = File.OpenRead(full);
                source.CopyTo(target);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Replaces the folder's saves with the archive's. Entries that would
    /// land outside the folder ("../") are refused before anything is touched.
    /// What is not a save (<see cref="NotSaves"/>) stays as it is, and an
    /// older archive's copy of it is not restored.
    /// </summary>
    public static void Unpack(byte[] archive, string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);

        var entries = new List<(ZipArchiveEntry Entry, string Target)>();
        foreach (var entry in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Archive entry outside the save folder: {entry.FullName}");
            }

            if (IsSave(entry.FullName.Replace('\\', '/')))
            {
                entries.Add((entry, target));
            }
        }

        if (Directory.Exists(folder))
        {
            foreach (var (_, full) in Files(folder))
            {
                File.Delete(full);
            }

            RemoveEmptySaveFolders(folder, folder);
        }

        Directory.CreateDirectory(folder);
        foreach (var (entry, target) in entries)
        {
            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    // The save folders left empty once their files are gone, deepest first; folders that hold or lead to what is not
    // saves stay.
    private static void RemoveEmptySaveFolders(string root, string folder)
    {
        foreach (var dir in Directory.EnumerateDirectories(folder))
        {
            if (!IsSave(Path.GetRelativePath(root, dir).Replace('\\', '/')))
            {
                continue;
            }

            RemoveEmptySaveFolders(root, dir);
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
            }
        }
    }
}
