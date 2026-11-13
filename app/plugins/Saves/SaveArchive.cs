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
public static class SaveArchive
{
    private static readonly DateTimeOffset FixedTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The folder's files, relative paths with '/', in a stable order.</summary>
    public static List<(string Relative, string Full)> Files(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(full => (Relative: Path.GetRelativePath(folder, full).Replace('\\', '/'), Full: full))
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
    /// Replaces the folder's content with the archive's. Entries that would
    /// land outside the folder ("../") are refused before anything is touched.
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

            entries.Add((entry, target));
        }

        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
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
}
