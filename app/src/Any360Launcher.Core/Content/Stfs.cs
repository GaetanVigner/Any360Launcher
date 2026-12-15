using System.Security.Cryptography;
using System.Text;

namespace Any360Launcher.Core;

/// <summary>Why an STFS package could not be read.</summary>
public enum StfsError
{
    None,
    NotPackage,
    Unsupported,
    Corrupt,
    UnsafePath,
}

/// <summary>An STFS package that could not be read; <see cref="Error"/> says why, the message is for the log.</summary>
public sealed class StfsException(StfsError error, string message) : Exception(message)
{
    public StfsError Error { get; } = error;
}

/// <summary>One file of a package: its forward-slash path from the package root and its size.</summary>
public sealed record StfsFile(string Path, long Size);

/// <summary>
/// A read-only STFS package (LIVE, PIRS or CON): how Xbox 360 Marketplace content and title updates are shipped.
/// <see cref="Open"/> reads the metadata (title ID, content type, content ID, display name) and checks the header hash,
/// which is what the content ID is. <see cref="LoadFiles"/> reads the file table, refuses any entry that could leave
/// the extraction folder and checks the hash tables; <see cref="ExtractTo"/> checks every data block against its SHA-1
/// before writing it. The package signature is not checked (it needs Microsoft's keys). Packages whose files are
/// stored in consecutive blocks or in block chains, under up to three levels of hash tables (any package size), are
/// supported; read/write (save game) layouts are refused as <see cref="StfsError.Unsupported"/>.
/// </summary>
public sealed class StfsPackage : IDisposable
{
    public const uint MarketplaceContentType = 0x00000002;
    public const uint TitleUpdateContentType = 0x000B0000;

    private const long BlockSize = 0x1000;
    private const long BlocksPerHashTable = 0xAA;
    private const long BlocksPerLevel1 = 0x70E4;
    private const int HashEntryBytes = 24;
    private const long LastBlock = 0xFFFFFF;
    private const int HeaderBytes = 0x400;
    private const int EntryBytes = 0x40;
    private const int MaxNameBytes = 0x28;
    private const int MaxEntries = 0x40000;
    private const int MaxDepth = 32;
    private const int RootParent = 0xFFFF;
    private const byte FlagConsecutive = 0x40;
    private const byte FlagDirectory = 0x80;
    private const int HashedHeaderStart = 0x344;
    private const int ContentIdOffset = 0x32C;
    private const int LicenseOffset = 0x22C;
    private const int DisplayNameOffset = 0x411;
    private const int DisplayNameBytes = 0x100;

    private sealed record Entry(string Path, List<long> Blocks, long Size, bool Directory);

    private readonly FileStream _in;
    private readonly byte[] _header = new byte[HeaderBytes];
    private long _base;
    private long _totalBlocks;
    private List<Entry> _entries = [];
    private List<byte[]> _level0 = [];

    private StfsPackage(FileStream stream) => _in = stream;

    public uint TitleId { get; private set; }

    public uint ContentType { get; private set; }

    public uint MediaId { get; private set; }

    /// <summary>The content ID (the header's SHA-1), 40 upper-case hex digits: also the installed folder's name.</summary>
    public string ContentId { get; private set; } = "";

    /// <summary>The English display name from the metadata, empty when there is none.</summary>
    public string DisplayName { get; private set; } = "";

    /// <summary>The licence bits of the entries that have flags set, combined as the content manager does.</summary>
    public uint LicenseMask { get; private set; }

    /// <summary>The files, after <see cref="LoadFiles"/>.</summary>
    public List<StfsFile> Files { get; private set; } = [];

    public long TotalBytes { get; private set; }

    /// <summary>Opens a package and reads its metadata; throws <see cref="StfsException"/> when it is not a valid one.</summary>
    public static StfsPackage Open(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var package = new StfsPackage(stream);
        try
        {
            package.ReadHeader();
            return package;
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    /// <summary>Reads only the metadata of a file, or null when it is not a valid package (for a quick look).</summary>
    public static StfsPackage? TryOpen(string path)
    {
        try
        {
            return Open(path);
        }
        catch (Exception e) when (e is StfsException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Dispose() => _in.Dispose();

    private static uint Be32(byte[] p, int at) => (uint)(p[at] << 24 | p[at + 1] << 16 | p[at + 2] << 8 | p[at + 3]);

    private static int Be16(byte[] p, int at) => p[at] << 8 | p[at + 1];

    private static long Le24(byte[] p, int at) => p[at] | p[at + 1] << 8 | p[at + 2] << 16;

    private static int Le16(byte[] p, int at) => p[at] | p[at + 1] << 8;

    private static StfsException Fail(StfsError error, string message) => new(error, message);

    private bool ReadAt(long offset, byte[] buffer, int at, int length)
    {
        if (offset < 0 || offset > _in.Length || length > _in.Length - offset)
        {
            return false;
        }

        _in.Seek(offset, SeekOrigin.Begin);
        _in.ReadExactly(buffer, at, length);
        return true;
    }

    // Read-only packages keep one copy of each hash table, interleaved with the data blocks: a level-0 table before
    // every 0xAA data blocks, a level-1 table after the first 0xAA blocks of every 0x70E4, and one level-2 table after
    // the first 0x70E4 blocks when the package has more. Positions in 0x1000-byte units after the header.
    private long BlockOffset(long block)
    {
        var index = block + block / BlocksPerHashTable + 1;
        if (block >= BlocksPerHashTable)
        {
            index += block / BlocksPerLevel1 + 1;
            if (block >= BlocksPerLevel1)
            {
                index += 1;
            }
        }

        return _base + index * BlockSize;
    }

    /// <summary>Where the level-<paramref name="level"/> hash table that covers <paramref name="block"/> is.</summary>
    private long HashTableOffset(long block, int level)
    {
        const long step0 = BlocksPerHashTable + 1;
        const long step1 = BlocksPerLevel1 + BlocksPerHashTable + 1;
        long index;
        if (level == 0)
        {
            if (block < BlocksPerHashTable)
            {
                index = 0;
            }
            else
            {
                index = block / BlocksPerHashTable * step0 + block / BlocksPerLevel1 + 1;
                if (block >= BlocksPerLevel1)
                {
                    index += 1;
                }
            }
        }
        else if (level == 1)
        {
            index = block < BlocksPerLevel1 ? step0 : block / BlocksPerLevel1 * step1 + 1;
        }
        else
        {
            index = step1;
        }

        return _base + index * BlockSize;
    }

    private void ReadHeader()
    {
        if (_in.Length < HeaderBytes || !ReadAt(0, _header, 0, HeaderBytes))
        {
            throw Fail(StfsError.NotPackage, "missing STFS header");
        }

        var magic = Encoding.ASCII.GetString(_header, 0, 4);
        if (magic is not ("LIVE" or "PIRS" or "CON "))
        {
            throw Fail(StfsError.NotPackage, "missing STFS header");
        }

        TitleId = Be32(_header, 0x360);
        ContentType = Be32(_header, 0x344);
        MediaId = Be32(_header, 0x354);
        ContentId = Convert.ToHexString(_header, ContentIdOffset, 20);
        for (var i = 0; i < 0x10; i++)
        {
            var at = LicenseOffset + i * 0x10;
            if (Be32(_header, at + 12) != 0)
            {
                LicenseMask |= Be32(_header, at + 8);
            }
        }

        var name = new byte[DisplayNameBytes];
        if (ReadAt(DisplayNameOffset, name, 0, name.Length))
        {
            var text = new StringBuilder();
            for (var i = 0; i + 1 < name.Length; i += 2)
            {
                var c = (char)(name[i] << 8 | name[i + 1]);
                if (c == 0)
                {
                    break;
                }

                text.Append(c);
            }

            DisplayName = text.ToString().Trim();
        }

        _base = (Be32(_header, 0x340) + 0xFFFL) & ~0xFFFL;
        if (_base < 0x1000 || _base > 0x100000)
        {
            throw Fail(StfsError.Corrupt, "invalid header size");
        }

        var hashed = new byte[_base - HashedHeaderStart];
        if (!ReadAt(HashedHeaderStart, hashed, 0, hashed.Length))
        {
            throw Fail(StfsError.Corrupt, "package header is truncated");
        }

        if (!SHA1.HashData(hashed).AsSpan().SequenceEqual(_header.AsSpan(ContentIdOffset, 20)))
        {
            throw Fail(StfsError.Corrupt, "header hash mismatch");
        }
    }

    private byte[] ReadTable(long offset)
    {
        var table = new byte[BlockSize];
        if (!ReadAt(offset, table, 0, table.Length))
        {
            throw Fail(StfsError.Corrupt, "hash table is outside the package");
        }

        return table;
    }

    private static void CheckChildren(byte[] parent, List<byte[]> children, int first, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (!parent.AsSpan(i * HashEntryBytes, 20).SequenceEqual(SHA1.HashData(children[first + i])))
            {
                throw Fail(StfsError.Corrupt, "hash table mismatch");
            }
        }
    }

    // Reads every hash table and checks the tree from the top hash in the header down to the level-0 tables, whose
    // entries are the data blocks' hashes.
    private void LoadHashTables()
    {
        _totalBlocks = Be32(_header, 0x395);
        if (_totalBlocks == 0)
        {
            throw Fail(StfsError.Corrupt, "package has no blocks");
        }

        if (_totalBlocks > BlocksPerLevel1 * BlocksPerHashTable)
        {
            throw Fail(StfsError.Corrupt, "too many blocks");
        }

        if (BlockOffset(_totalBlocks - 1) + BlockSize > _in.Length)
        {
            throw Fail(StfsError.Corrupt, "package is truncated");
        }

        var groups0 = (_totalBlocks + BlocksPerHashTable - 1) / BlocksPerHashTable;
        _level0 = [];
        for (long g = 0; g < groups0; g++)
        {
            _level0.Add(ReadTable(HashTableOffset(g * BlocksPerHashTable, 0)));
        }

        var top = _header.AsSpan(0x381, 20);
        if (_totalBlocks <= BlocksPerHashTable)
        {
            if (!SHA1.HashData(_level0[0]).AsSpan().SequenceEqual(top))
            {
                throw Fail(StfsError.Corrupt, "top hash mismatch");
            }

            return;
        }

        var groups1 = (_totalBlocks + BlocksPerLevel1 - 1) / BlocksPerLevel1;
        var level1 = new List<byte[]>();
        for (long g = 0; g < groups1; g++)
        {
            var table = ReadTable(HashTableOffset(g * BlocksPerLevel1, 1));
            var first = (int)(g * BlocksPerHashTable);
            CheckChildren(table, _level0, first, (int)Math.Min(BlocksPerHashTable, groups0 - first));
            level1.Add(table);
        }

        if (_totalBlocks <= BlocksPerLevel1)
        {
            if (!SHA1.HashData(level1[0]).AsSpan().SequenceEqual(top))
            {
                throw Fail(StfsError.Corrupt, "top hash mismatch");
            }

            return;
        }

        var level2 = ReadTable(HashTableOffset(0, 2));
        if (!SHA1.HashData(level2).AsSpan().SequenceEqual(top))
        {
            throw Fail(StfsError.Corrupt, "top hash mismatch");
        }

        CheckChildren(level2, level1, 0, (int)groups1);
    }

    /// <summary>The block after <paramref name="block"/> in its file's chain (its level-0 hash entry).</summary>
    private long NextBlock(long block)
    {
        var entry = _level0[(int)(block / BlocksPerHashTable)].AsSpan((int)(block % BlocksPerHashTable) * HashEntryBytes);
        return entry[21] << 16 | entry[22] << 8 | entry[23];
    }

    /// <summary>The blocks of a file, in order: consecutive, or following the chain of a fragmented file.</summary>
    private List<long> FileBlocks(long start, long size, bool consecutive, string path)
    {
        var count = (size + BlockSize - 1) / BlockSize;
        var blocks = new List<long>((int)Math.Min(count, 1 << 20));
        var block = start;
        var seen = consecutive ? null : new HashSet<long>();
        for (long i = 0; i < count; i++)
        {
            if (block >= _totalBlocks || (seen is not null && !seen.Add(block)))
            {
                throw Fail(StfsError.Corrupt, "package is truncated: " + path);
            }

            blocks.Add(block);
            block = consecutive ? block + 1 : NextBlock(block);
        }

        return blocks;
    }

    private bool BlockHashMatches(long block, ReadOnlySpan<byte> data) =>
        SHA1.HashData(data).AsSpan().SequenceEqual(
            _level0[(int)(block / BlocksPerHashTable)].AsSpan((int)(block % BlocksPerHashTable) * HashEntryBytes, 20));

    /// <summary>Reads the file table; throws <see cref="StfsException"/> for an unsafe, damaged or unsupported one.</summary>
    public void LoadFiles()
    {
        if (_header[0x379] != 0x24)
        {
            throw Fail(StfsError.Unsupported, "unknown volume descriptor");
        }

        if ((_header[0x37B] & 1) == 0)
        {
            throw Fail(StfsError.Unsupported, "read/write package layout");
        }

        LoadHashTables();
        var tableBlocks = Le16(_header, 0x37C);
        var firstBlock = Le24(_header, 0x37E);
        const int entriesPerBlock = (int)(BlockSize / EntryBytes);
        if (tableBlocks == 0 || tableBlocks * entriesPerBlock > MaxEntries || firstBlock >= _totalBlocks)
        {
            throw Fail(StfsError.Corrupt, "invalid file table size");
        }

        // The file table is a block chain like a fragmented file.
        var tableChain = FileBlocks(firstBlock, tableBlocks * BlockSize, false, "file table");
        var table = new byte[tableBlocks * BlockSize];
        for (var i = 0; i < tableBlocks; i++)
        {
            var block = tableChain[i];
            if (!ReadAt(BlockOffset(block), table, (int)(i * BlockSize), (int)BlockSize))
            {
                throw Fail(StfsError.Corrupt, "file table is outside the package");
            }

            if (!BlockHashMatches(block, table.AsSpan((int)(i * BlockSize), (int)BlockSize)))
            {
                throw Fail(StfsError.Corrupt, "file table hash mismatch");
            }
        }

        var count = tableBlocks * entriesPerBlock;
        var raw = new (string Name, byte Flags, long Start, long Size, int Parent, bool Used)[count];
        var ended = false;
        for (var i = 0; i < count; i++)
        {
            var at = i * EntryBytes;
            var nameLength = table[at + 0x28] & 0x3F;
            if (nameLength == 0)
            {
                ended = true;
                continue;
            }

            if (ended)
            {
                throw Fail(StfsError.Corrupt, "file table entry after the end of the table");
            }

            if (nameLength > MaxNameBytes)
            {
                throw Fail(StfsError.Corrupt, "invalid entry name length");
            }

            raw[i] = (Encoding.Latin1.GetString(table, at, nameLength), table[at + 0x28], Le24(table, at + 0x2F),
                Be32(table, at + 0x34), Be16(table, at + 0x32), true);
        }

        var entries = new List<Entry>();
        var files = new List<StfsFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        for (var i = 0; i < count; i++)
        {
            if (!raw[i].Used)
            {
                continue;
            }

            var parts = new List<string>();
            for (int index = i, depth = 0; ; depth++)
            {
                if (depth > MaxDepth)
                {
                    throw Fail(StfsError.Corrupt, "directories are nested too deeply");
                }

                var entry = raw[index];
                if (!IsSafeName(entry.Name))
                {
                    throw Fail(StfsError.UnsafePath, "unsafe entry name: " + Printable(entry.Name));
                }

                parts.Add(entry.Name);
                if (entry.Parent == RootParent)
                {
                    break;
                }

                if (entry.Parent >= count || !raw[entry.Parent].Used || (raw[entry.Parent].Flags & FlagDirectory) == 0)
                {
                    throw Fail(StfsError.Corrupt, "entry has no parent directory: " + Printable(entry.Name));
                }

                index = entry.Parent;
            }

            parts.Reverse();
            var path = string.Join('/', parts);
            if (!seen.Add(path))
            {
                throw Fail(StfsError.Corrupt, "duplicate entry: " + path);
            }

            var directory = (raw[i].Flags & FlagDirectory) != 0;
            if (directory)
            {
                entries.Add(new Entry(path, [], 0, true));
                continue;
            }

            var size = raw[i].Size;
            if (size > 0 && raw[i].Start >= LastBlock)
            {
                throw Fail(StfsError.Corrupt, "package is truncated: " + path);
            }

            var blocks = FileBlocks(raw[i].Start, size, (raw[i].Flags & FlagConsecutive) != 0, path);
            entries.Add(new Entry(path, blocks, size, false));
            files.Add(new StfsFile(path, size));
            total += size;
        }

        _entries = entries;
        Files = files;
        TotalBytes = total;
    }

    /// <summary>
    /// Extracts every file into <paramref name="root"/> (an empty folder the caller owns), checking each block's hash
    /// before writing it. <paramref name="progress"/> gets the bytes written so far.
    /// </summary>
    public void ExtractTo(string root, Action<long>? progress, CancellationToken cancel)
    {
        var rootFull = Path.GetFullPath(root);
        var buffer = new byte[BlocksPerHashTable * BlockSize];
        foreach (var entry in _entries)
        {
            cancel.ThrowIfCancellationRequested();
            var dest = Path.GetFullPath(Path.Combine(rootFull, entry.Path.Replace('/', Path.DirectorySeparatorChar)));
            var relative = Path.GetRelativePath(rootFull, dest);
            if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                throw Fail(StfsError.UnsafePath, "entry leaves the extraction folder: " + entry.Path);
            }

            if (entry.Directory)
            {
                Directory.CreateDirectory(dest);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write);
            var remaining = entry.Size;
            for (var at = 0; at < entry.Blocks.Count;)
            {
                cancel.ThrowIfCancellationRequested();
                // A run of blocks that follow each other on disk: the same level-0 group, in order.
                var first = entry.Blocks[at];
                var run = 1;
                while (at + run < entry.Blocks.Count && run < BlocksPerHashTable && entry.Blocks[at + run] == first + run
                       && (first + run) % BlocksPerHashTable != 0)
                {
                    run++;
                }

                if (!ReadAt(BlockOffset(first), buffer, 0, (int)(run * BlockSize)))
                {
                    throw Fail(StfsError.Corrupt, "cannot read " + entry.Path);
                }

                for (var i = 0; i < run; i++)
                {
                    if (!BlockHashMatches(first + i, buffer.AsSpan((int)(i * BlockSize), (int)BlockSize)))
                    {
                        throw Fail(StfsError.Corrupt, "block hash mismatch in " + entry.Path);
                    }
                }

                var bytes = Math.Min(run * BlockSize, remaining);
                output.Write(buffer, 0, (int)bytes);
                remaining -= bytes;
                at += run;
                progress?.Invoke(bytes);
            }
        }
    }

    private static readonly string[] DeviceNames = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"];

    /// <summary>One path component: printable ASCII, no separator, drive or stream marker, no device name.</summary>
    public static bool IsSafeName(string name)
    {
        if (name.Length == 0 || name is "." or ".." || name[^1] is ' ' or '.')
        {
            return false;
        }

        foreach (var c in name)
        {
            if (c < 0x20 || c >= 0x7F || "\\/:*?\"<>|".Contains(c))
            {
                return false;
            }
        }

        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return !DeviceNames.Contains(stem)
            && !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }

    private static string Printable(string name) => new([.. name.Select(c => c < 0x20 || c >= 0x7F ? '?' : c)]);
}
