using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Any360Launcher.Tests;

/// <summary>
/// Writes valid read-only STFS packages for the tests: a LIVE header whose content ID is its SHA-1, a file table and
/// the data blocks under one, two or three levels of hash tables (as many as the block count needs), with each block's
/// next block in its level-0 entry. A file can be stored fragmented (its blocks in reverse order, linked by the chain).
/// </summary>
internal sealed class StfsBuilder
{
    private const int BlockSize = 0x1000;
    private const int Base = 0xA000;
    private const long PerTable = 0xAA;
    private const long PerLevel1 = 0x70E4;

    public uint TitleId { get; set; } = 0x4D5307DC;

    public uint ContentType { get; set; } = 0x00000002;

    public string DisplayName { get; set; } = "Test Pack";

    public uint LicenseMask { get; set; } = 0x1;

    /// <summary>Paths with '/' for folders; folders are created as needed. Data null: that many zero bytes.</summary>
    public List<(string Path, byte[]? Data, long Size, bool Fragmented)> Files { get; } = [];

    /// <summary>A raw entry name to put instead of the first file's last component (unsafe-name tests).</summary>
    public string? RawFirstName { get; set; }

    public StfsBuilder Add(string path, string text, bool fragmented = false) => Add(path, Encoding.UTF8.GetBytes(text), fragmented);

    public StfsBuilder Add(string path, byte[] data, bool fragmented = false)
    {
        Files.Add((path, data, data.Length, fragmented));
        return this;
    }

    /// <summary>A file of <paramref name="size"/> zero bytes (big packages without big arrays).</summary>
    public StfsBuilder AddZeros(string path, long size)
    {
        Files.Add((path, null, size, false));
        return this;
    }

    private sealed record Node(string Name, bool Directory, int Parent, int File);

    // The same layout the console uses for read-only packages (see StfsPackage): one level-0 table per 0xAA blocks,
    // a level-1 table per 0x70E4, one level-2 table.
    public static long BlockOffset(long block)
    {
        var index = block + block / PerTable + 1;
        if (block >= PerTable)
        {
            index += block / PerLevel1 + 1;
            if (block >= PerLevel1)
            {
                index += 1;
            }
        }

        return Base + index * BlockSize;
    }

    private static long TableOffset(long block, int level)
    {
        const long step0 = PerTable + 1;
        const long step1 = PerLevel1 + PerTable + 1;
        long index = level switch
        {
            0 when block < PerTable => 0,
            0 => block / PerTable * step0 + block / PerLevel1 + 1 + (block >= PerLevel1 ? 1 : 0),
            1 => block < PerLevel1 ? step0 : block / PerLevel1 * step1 + 1,
            _ => step1,
        };
        return Base + index * BlockSize;
    }

    /// <summary>Writes the package to <paramref name="path"/> and returns its content ID (40 hex digits).</summary>
    public string WriteTo(string path)
    {
        var nodes = new List<Node>();
        var folders = new Dictionary<string, int>();
        for (var f = 0; f < Files.Count; f++)
        {
            var parts = Files[f].Path.Split('/');
            var parent = 0xFFFF;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var key = string.Join('/', parts[..(i + 1)]);
                if (!folders.TryGetValue(key, out var index))
                {
                    index = nodes.Count;
                    nodes.Add(new Node(parts[i], true, parent, -1));
                    folders[key] = index;
                }

                parent = index;
            }

            nodes.Add(new Node(f == 0 && RawFirstName is not null ? RawFirstName : parts[^1], false, parent, f));
        }

        // Block 0 is the file table; then each file's blocks.
        var fileBlocks = new List<long>[Files.Count];
        long next = 1;
        for (var f = 0; f < Files.Count; f++)
        {
            var count = (Files[f].Size + BlockSize - 1) / BlockSize;
            var blocks = new List<long>();
            for (long b = 0; b < count; b++)
            {
                blocks.Add(next + b);
            }

            if (Files[f].Fragmented)
            {
                blocks.Reverse();
            }

            fileBlocks[f] = blocks;
            next += count;
        }

        var total = next;
        var table = new byte[BlockSize];
        for (var i = 0; i < nodes.Count; i++)
        {
            var entry = table.AsSpan(i * 0x40, 0x40);
            var name = Encoding.Latin1.GetBytes(nodes[i].Name);
            name.CopyTo(entry);
            var file = nodes[i].File;
            var blocks = file < 0 ? [] : fileBlocks[file];
            var consecutive = file >= 0 && !Files[file].Fragmented;
            entry[0x28] = (byte)(name.Length | (nodes[i].Directory ? 0x80 : 0) | (consecutive ? 0x40 : 0));
            WriteLe24(entry[0x29..], blocks.Count);
            WriteLe24(entry[0x2C..], blocks.Count);
            WriteLe24(entry[0x2F..], blocks.Count > 0 ? (int)blocks[0] : 0);
            BinaryPrimitives.WriteUInt16BigEndian(entry[0x32..], (ushort)nodes[i].Parent);
            BinaryPrimitives.WriteUInt32BigEndian(entry[0x34..], file < 0 ? 0u : (uint)Files[file].Size);
        }

        // Each block's content and the block after it in its chain.
        var nextOf = new long[total];
        nextOf[0] = 0xFFFFFF;
        var dataOf = new (int File, long Part)[total];
        dataOf[0] = (-1, 0);
        for (var f = 0; f < Files.Count; f++)
        {
            for (var b = 0; b < fileBlocks[f].Count; b++)
            {
                nextOf[fileBlocks[f][b]] = b + 1 < fileBlocks[f].Count ? fileBlocks[f][b + 1] : 0xFFFFFF;
                dataOf[fileBlocks[f][b]] = (f, b);
            }
        }

        using var output = new FileStream(path, FileMode.Create, FileAccess.ReadWrite);
        output.SetLength(BlockOffset(total - 1) + BlockSize);
        var zero = new byte[BlockSize];
        var zeroHash = SHA1.HashData(zero);
        var level0 = new byte[(total + PerTable - 1) / PerTable][];
        for (long block = 0; block < total; block++)
        {
            byte[] data;
            if (block == 0)
            {
                data = table;
            }
            else
            {
                var (f, part) = dataOf[block];
                data = Files[f].Data is { } bytes ? Slice(bytes, part) : zero;
            }

            var g = block / PerTable;
            level0[g] ??= new byte[BlockSize];
            var hashEntry = level0[g].AsSpan((int)(block % PerTable) * 24, 24);
            (ReferenceEquals(data, zero) ? zeroHash : SHA1.HashData(data)).CopyTo(hashEntry);
            hashEntry[20] = 0x80;
            hashEntry[21] = (byte)(nextOf[block] >> 16);
            hashEntry[22] = (byte)(nextOf[block] >> 8);
            hashEntry[23] = (byte)nextOf[block];
            if (!ReferenceEquals(data, zero))
            {
                output.Position = BlockOffset(block);
                output.Write(data);
            }
        }

        for (var g = 0; g < level0.Length; g++)
        {
            output.Position = TableOffset(g * PerTable, 0);
            output.Write(level0[g]);
        }

        byte[] top;
        if (total <= PerTable)
        {
            top = SHA1.HashData(level0[0]);
        }
        else
        {
            var level1 = new byte[(total + PerLevel1 - 1) / PerLevel1][];
            for (var g = 0; g < level0.Length; g++)
            {
                level1[g / PerTable] ??= new byte[BlockSize];
                SHA1.HashData(level0[g]).CopyTo(level1[g / PerTable], (int)(g % PerTable) * 24);
            }

            for (var g = 0; g < level1.Length; g++)
            {
                output.Position = TableOffset(g * PerLevel1, 1);
                output.Write(level1[g]);
            }

            if (total <= PerLevel1)
            {
                top = SHA1.HashData(level1[0]);
            }
            else
            {
                var level2 = new byte[BlockSize];
                for (var g = 0; g < level1.Length; g++)
                {
                    SHA1.HashData(level1[g]).CopyTo(level2, g * 24);
                }

                output.Position = TableOffset(0, 2);
                output.Write(level2);
                top = SHA1.HashData(level2);
            }
        }

        var header = new byte[Base];
        Encoding.ASCII.GetBytes("LIVE").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x22C + 8), LicenseMask);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x22C + 12), LicenseMask == 0 ? 0u : 1u);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x340), 0x971A);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x344), ContentType);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x354), 0x12345678);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x360), TitleId);
        header[0x379] = 0x24;
        header[0x37B] = 1;
        header[0x37C] = 1;
        WriteLe24(header.AsSpan(0x37E), 0);
        top.CopyTo(header, 0x381);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x395), (uint)total);
        Encoding.BigEndianUnicode.GetBytes(DisplayName).CopyTo(header, 0x411);
        var contentId = SHA1.HashData(header.AsSpan(0x344, Base - 0x344));
        contentId.CopyTo(header, 0x32C);
        output.Position = 0;
        output.Write(header);
        return Convert.ToHexString(contentId);
    }

    private static byte[] Slice(byte[] data, long part)
    {
        var block = new byte[BlockSize];
        var from = (int)(part * BlockSize);
        data.AsSpan(from, Math.Min(BlockSize, data.Length - from)).CopyTo(block);
        return block;
    }

    private static void WriteLe24(Span<byte> at, int value)
    {
        at[0] = (byte)value;
        at[1] = (byte)(value >> 8);
        at[2] = (byte)(value >> 16);
    }
}
