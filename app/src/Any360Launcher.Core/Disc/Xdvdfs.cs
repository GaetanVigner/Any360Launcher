using System.Buffers.Binary;
using System.Text;

namespace Any360Launcher.Core;

/// <summary>
/// A read-only Xbox 360 game disc image (XDVDFS). A port of CrackdownRewrite's
/// src/xdvdfs.cpp (same offsets, limits and checks): Open reads and validates
/// the whole directory tree, files are read on demand.
/// </summary>
public sealed class XdvdfsImage : IDisposable
{
    public const int SectorBytes = 2048;
    public const int MaxDepth = 32;
    public const int MaxEntries = 0x40000;
    public const long MaxDirectoryBytes = 16L << 20;
    public const int MaxPathBytes = 512;

    private static readonly byte[] VolumeMagic = Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA");
    private const long DescriptorSector = 32;
    private const int RootFieldsOffset = 20;
    private const int TrailingMagicOffset = 0x7EC;
    // The bare volume of an extracted image, then where the game partition starts on XGD2, XGD3 and XGD1 discs.
    public static readonly long[] PartitionOffsets = [0, 0xFD90000, 0x2090000, 0x18300000];
    private const int EntryHeaderBytes = 14;
    private const byte DirectoryAttribute = 0x10;
    private const ushort PaddingChild = 0xFFFF;

    private readonly FileStream _stream;
    private readonly Dictionary<string, XdvdfsFile> _index = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<uint> _directories = [];
    private long _directoryBytes;
    private int _entries;

    public long ImageSize { get; }

    public long PartitionOffset { get; private set; }

    public List<XdvdfsFile> Files { get; } = [];

    private XdvdfsImage(FileStream stream)
    {
        _stream = stream;
        ImageSize = stream.Length;
    }

    /// <summary>Opens and validates an image; throws XdvdfsException saying what is wrong.</summary>
    public static XdvdfsImage Open(string path)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new XdvdfsException(XdvdfsStatus.IoError, $"cannot open the file: {e.Message}");
        }

        var image = new XdvdfsImage(stream);
        try
        {
            var (offset, rootSector, rootSize) = image.LocateVolume();
            image.PartitionOffset = offset;
            image.Directory(rootSector, rootSize, "", 0);
            foreach (var file in image.Files)
            {
                image._index[file.Path] = file;
            }

            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    public XdvdfsFile? Find(string path) => _index.GetValueOrDefault(path.Replace('\\', '/'));

    /// <summary>True when the file's data lies inside the image file. A truncated image still lists the files it lost.</summary>
    public bool Contains(XdvdfsFile file) =>
        file.Size == 0 || (file.Offset <= ImageSize && file.Size <= ImageSize - file.Offset);

    /// <summary>Reads at an absolute offset; false when the range leaves the image.</summary>
    public bool ReadAt(long offset, Span<byte> buffer)
    {
        if (offset < 0 || offset > ImageSize || buffer.Length > ImageSize - offset)
        {
            return false;
        }

        lock (_stream)
        {
            _stream.Position = offset;
            _stream.ReadExactly(buffer);
        }

        return true;
    }

    /// <summary>Copies one file of the image to a stream, reporting the bytes copied.</summary>
    public void CopyTo(XdvdfsFile file, Stream destination, Action<long>? progress = null, CancellationToken cancel = default)
    {
        if (!Contains(file))
        {
            throw new XdvdfsException(XdvdfsStatus.Truncated, $"'{file.Path}' lies beyond the end of the image");
        }

        var buffer = new byte[1 << 20];
        long done = 0;
        while (done < file.Size)
        {
            cancel.ThrowIfCancellationRequested();
            var chunk = (int)Math.Min(buffer.Length, file.Size - done);
            if (!ReadAt(file.Offset + done, buffer.AsSpan(0, chunk)))
            {
                throw new XdvdfsException(XdvdfsStatus.IoError, $"cannot read '{file.Path}'");
            }

            destination.Write(buffer, 0, chunk);
            done += chunk;
            progress?.Invoke(chunk);
        }
    }

    public void Dispose() => _stream.Dispose();

    // ---- volume and tree --------------------------------------------------------

    private (long Offset, uint RootSector, uint RootSize) LocateVolume()
    {
        var cutShort = false;
        var descriptor = new byte[SectorBytes];
        foreach (var offset in PartitionOffsets)
        {
            var at = offset + DescriptorSector * SectorBytes;
            if (at > ImageSize || SectorBytes > ImageSize - at || !ReadAt(at, descriptor))
            {
                continue;
            }

            if (!descriptor.AsSpan(0, VolumeMagic.Length).SequenceEqual(VolumeMagic)
                || !descriptor.AsSpan(TrailingMagicOffset, VolumeMagic.Length).SequenceEqual(VolumeMagic))
            {
                continue;
            }

            var sector = BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(RootFieldsOffset));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(descriptor.AsSpan(RootFieldsOffset + 4));
            var rootAt = offset + (long)sector * SectorBytes;
            if (rootAt > ImageSize || size > ImageSize - rootAt)
            {
                cutShort = true;
                continue;
            }

            return (offset, sector, size);
        }

        throw cutShort
            ? new XdvdfsException(XdvdfsStatus.Truncated, "the root directory lies beyond the end of the image")
            : new XdvdfsException(XdvdfsStatus.NotAnImage, "no volume descriptor");
    }

    // The entries of one directory form a binary tree walked without recursion; only nested directories recurse.
    private void Directory(uint sector, uint size, string prefix, int depth)
    {
        if (size == 0)
        {
            return;
        }

        var at = PartitionOffset + (long)sector * SectorBytes;
        if (at > ImageSize || size > ImageSize - at)
        {
            throw new XdvdfsException(XdvdfsStatus.Truncated, $"directory '{prefix}' lies beyond the end of the image");
        }

        if (size > MaxDirectoryBytes - _directoryBytes)
        {
            throw new XdvdfsException(XdvdfsStatus.Corrupt, "the directories are too large");
        }

        if (!_directories.Add(sector))
        {
            throw new XdvdfsException(XdvdfsStatus.Corrupt, $"directory '{prefix}' was already read");
        }

        _directoryBytes += size;
        var data = new byte[size];
        if (!ReadAt(at, data))
        {
            throw new XdvdfsException(XdvdfsStatus.IoError, $"cannot read directory '{prefix}'");
        }

        if (size >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == 0xFFFFFFFFu)
        {
            return;
        }

        var visited = new bool[size / 4 + 1];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<uint>();
        uint node = 0;
        var haveNode = true;
        while (true)
        {
            while (haveNode)
            {
                if (node > size || size - node < EntryHeaderBytes)
                {
                    throw new XdvdfsException(XdvdfsStatus.Corrupt, $"directory entry outside directory '{prefix}'");
                }

                if (visited[node / 4])
                {
                    throw new XdvdfsException(XdvdfsStatus.Corrupt, $"directory entry reached twice in '{prefix}'");
                }

                visited[node / 4] = true;
                pending.Push(node);
                var left = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)node));
                haveNode = left != 0 && left != PaddingChild;
                node = (uint)left * 4;
            }

            if (pending.Count == 0)
            {
                return;
            }

            node = pending.Pop();
            Entry(data, node, prefix, depth, names);
            var right = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)node + 2));
            haveNode = right != 0 && right != PaddingChild;
            node = (uint)right * 4;
        }
    }

    private void Entry(byte[] data, uint node, string prefix, int depth, HashSet<string> names)
    {
        var p = data.AsSpan((int)node);
        var sector = BinaryPrimitives.ReadUInt32LittleEndian(p[4..]);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(p[8..]);
        var attributes = p[12];
        int nameLength = p[13];
        if (nameLength == 0 || data.Length - node - EntryHeaderBytes < nameLength)
        {
            throw new XdvdfsException(XdvdfsStatus.Corrupt, $"malformed directory entry in '{prefix}'");
        }

        var nameBytes = p.Slice(EntryHeaderBytes, nameLength);
        var name = Encoding.Latin1.GetString(nameBytes);
        if (!IsSafeName(name))
        {
            throw new XdvdfsException(XdvdfsStatus.UnsafeName, $"unsafe entry name '{Printable(name)}'");
        }

        if (!names.Add(name))
        {
            throw new XdvdfsException(XdvdfsStatus.UnsafeName, $"names differ only in case: '{Printable(name)}'");
        }

        if (++_entries > MaxEntries)
        {
            throw new XdvdfsException(XdvdfsStatus.Corrupt, "too many directory entries");
        }

        var path = prefix + name;
        if (path.Length > MaxPathBytes)
        {
            throw new XdvdfsException(XdvdfsStatus.Corrupt, $"path too long: '{Printable(path)}'");
        }

        if ((attributes & DirectoryAttribute) != 0)
        {
            if (depth + 1 > MaxDepth)
            {
                throw new XdvdfsException(XdvdfsStatus.Corrupt, $"directories are nested too deeply at '{Printable(path)}'");
            }

            Directory(sector, size, path + "/", depth + 1);
            return;
        }

        Files.Add(new XdvdfsFile(path, PartitionOffset + (long)sector * SectorBytes, size));
    }

    /// <summary>
    /// One printable-ASCII path component: no separators, drive or stream
    /// markers, no reserved device name, no trailing dot or space.
    /// </summary>
    public static bool IsSafeName(string name)
    {
        if (name.Length == 0 || name is "." or "..")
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

        if (name[^1] is ' ' or '.')
        {
            return false;
        }

        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$")
        {
            return false;
        }

        return !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }

    private static string Printable(string text) =>
        new([.. text.Take(64).Select(c => c < 0x20 || c >= 0x7F ? '?' : c)]);
}

public sealed record XdvdfsFile(string Path, long Offset, long Size);

public enum XdvdfsStatus
{
    IoError,
    NotAnImage,
    Truncated,
    Corrupt,
    UnsafeName,
}

public sealed class XdvdfsException(XdvdfsStatus status, string message) : Exception(message)
{
    public XdvdfsStatus Status { get; } = status;
}
