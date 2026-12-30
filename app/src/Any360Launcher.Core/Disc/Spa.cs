using NetVue.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Any360Launcher.Core;

/// <summary>
/// A title's metadata from its XEX: the C# twin of Any360's
/// tools/title_metadata.py (docs/TITLE_BUNDLE.md), so the launcher reads a
/// freshly installed game without Python. The XEX header gives the title id,
/// version, resources, load address and key; only the SPA resource (an XDBF
/// database) is decrypted — AES-128-CBC from the block before it, "basic"
/// compression runs mapped back to the image. A "normal" (LZX) compressed image
/// is decrypted whole, its SHA-1-chained blocks joined and decoded up to the
/// end of the resource (<see cref="Lzx"/>).
/// </summary>
public sealed class XexFile
{
    public static readonly byte[] RetailKey = Convert.FromHexString("20B185A59D28FDC340583FBB0896BF91");
    public static readonly byte[] DevkitKey = new byte[16];

    private readonly byte[] _data;
    private readonly int _imageOffset;
    private readonly byte[] _fileKey;
    private readonly Dictionary<uint, int> _headers = [];
    private readonly ushort _encryption;
    private readonly List<(long Image, long Length, long? Stream)> _runs = [];
    private readonly ushort _compression;
    private readonly uint _windowSize;
    private readonly uint _firstBlockSize;
    private readonly byte[] _firstBlockHash = [];
    private readonly uint _imageSize;
    private readonly Dictionary<byte[], byte[]> _lzxImage = [];

    public uint TitleId { get; }

    public uint Version { get; }

    public uint LoadAddress { get; }

    public XexFile(byte[] data)
    {
        if (data.Length < 0x18 || !data.AsSpan(0, 4).SequenceEqual("XEX2"u8))
        {
            throw new SpaException("not an XEX2 file");
        }

        _data = data;
        _imageOffset = (int)U32(0x08);
        var security = (int)U32(0x10);
        var count = U32(0x14);
        for (var i = 0; i < count; i++)
        {
            _headers[U32(0x18 + 8 * i)] = (int)U32(0x1C + 8 * i);
        }

        LoadAddress = U32(security + 0x110);
        _fileKey = data[(security + 0x150)..(security + 0x160)];

        if (!_headers.TryGetValue(0x00040006, out var execution))
        {
            throw new SpaException("no execution info header");
        }

        Version = U32(execution + 4);
        TitleId = U32(execution + 12);

        if (!_headers.TryGetValue(0x000003FF, out var format))
        {
            throw new SpaException("no file format header");
        }

        var infoSize = U32(format);
        _encryption = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(format + 4));
        var compression = _compression = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(format + 6));
        if (compression == 0)
        {
            _runs.Add((0, data.Length - _imageOffset, 0));
        }
        else if (compression == 1)
        {
            long image = 0, stream = 0;
            for (var i = 0; i < (infoSize - 8) / 8; i++)
            {
                var size = U32(format + 8 + 8 * i);
                var zeros = U32(format + 12 + 8 * i);
                if (size > 0)
                {
                    _runs.Add((image, size, stream));
                }

                if (zeros > 0)
                {
                    _runs.Add((image + size, zeros, null));
                }

                image += size + zeros;
                stream += size;
            }
        }
        else if (compression == 2)
        {
            _windowSize = U32(format + 8);
            _firstBlockSize = U32(format + 12);
            _firstBlockHash = data[(format + 16)..(format + 36)];
            _imageSize = U32(security + 0x004);
        }
        else
        {
            throw new SpaException($"unknown XEX compression {compression}");
        }
    }

    private uint U32(int offset) => BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(offset));

    /// <summary>(name, address, size) of every resource of the image.</summary>
    public List<(string Name, uint Address, uint Size)> Resources()
    {
        if (!_headers.TryGetValue(0x000002FF, out var at))
        {
            return [];
        }

        var size = U32(at);
        var list = new List<(string, uint, uint)>();
        for (var i = 0; i < (size - 4) / 16; i++)
        {
            var name = Encoding.ASCII.GetString(_data, at + 4 + 16 * i, 8).TrimEnd('\0');
            list.Add((name, U32(at + 12 + 16 * i), U32(at + 16 + 16 * i)));
        }

        return list;
    }

    private byte[] Stream(long start, int length, byte[] key)
    {
        var begin = start - start % 16;
        var end = start + length;
        end += (16 - end % 16) % 16;
        var cipher = _data.AsSpan((int)(_imageOffset + begin), (int)(end - begin)).ToArray();
        if (_encryption == 0)
        {
            return cipher.AsSpan((int)(start - begin), length).ToArray();
        }

        using var aes = Aes.Create();
        aes.Key = key;
        var session = aes.DecryptEcb(_fileKey, PaddingMode.None);
        aes.Key = session;
        var iv = begin == 0 ? new byte[16] : _data.AsSpan((int)(_imageOffset + begin - 16), 16).ToArray();
        var plain = aes.DecryptCbc(cipher, iv, PaddingMode.None);
        return plain.AsSpan((int)(start - begin), length).ToArray();
    }

    /// <summary>The LZX stream of a normal-compression image: the decrypted file's hashed blocks, their chunks joined.</summary>
    private byte[] LzxBlocks(byte[] key)
    {
        var stream = _encryption != 0 ? Stream(0, _data.Length - _imageOffset - (_data.Length - _imageOffset) % 16, key) : _data[_imageOffset..];
        var output = new List<byte>(stream.Length);
        long at = 0;
        var size = _firstBlockSize;
        var digest = _firstBlockHash;
        while (size != 0)
        {
            if (at + size > stream.Length || !SHA1.HashData(stream.AsSpan((int)at, (int)size)).AsSpan().SequenceEqual(digest))
            {
                throw new SpaException("an LZX block does not match its hash (wrong key or damaged file)");
            }

            var block = stream.AsSpan((int)at, (int)size);
            var nextSize = BinaryPrimitives.ReadUInt32BigEndian(block);
            var nextDigest = block[4..24].ToArray();
            var p = 24;
            while (true)
            {
                var chunk = (block[p] << 8) | block[p + 1];
                p += 2;
                if (chunk == 0)
                {
                    break;
                }

                output.AddRange(block.Slice(p, chunk));
                p += chunk;
            }

            at += size;
            size = nextSize;
            digest = nextDigest;
        }

        return [.. output];
    }

    private byte[] LzxImage(byte[] key, int length)
    {
        if (!_lzxImage.TryGetValue(key, out var cached) || cached.Length < length)
        {
            var windowBits = 31 - System.Numerics.BitOperations.LeadingZeroCount(_windowSize);
            cached = Lzx.Decompress(LzxBlocks(key), windowBits, (int)_imageSize, length);
            _lzxImage[key] = cached;
        }

        return cached;
    }

    /// <summary>Bytes of the loaded image at a guest address.</summary>
    public byte[] Read(uint address, int length, byte[] key)
    {
        var offset = (long)address - LoadAddress;
        if (_compression == 2)
        {
            if (offset < 0 || offset + length > _imageSize)
            {
                throw new SpaException("image range beyond the file");
            }

            return LzxImage(key, (int)(offset + length)).AsSpan((int)offset, length).ToArray();
        }

        var output = new byte[length];
        var filled = 0;
        foreach (var (image, size, stream) in _runs)
        {
            var lo = Math.Max(offset, image);
            var hi = Math.Min(offset + length, image + size);
            if (lo >= hi)
            {
                continue;
            }

            if (filled != lo - offset)
            {
                throw new SpaException("image range not covered by the file");
            }

            if (stream is { } s)
            {
                Stream(s + lo - image, (int)(hi - lo), key).CopyTo(output, filled);
            }

            filled += (int)(hi - lo);
        }

        if (filled != length)
        {
            throw new SpaException("image range beyond the file");
        }

        return output;
    }

    /// <summary>The title's SPA (XDBF) resource, decrypted.</summary>
    public byte[] Spa()
    {
        var name = TitleId.ToString("X8");
        foreach (var (resource, address, size) in Resources())
        {
            if (!string.Equals(resource, name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var key in new[] { RetailKey, DevkitKey })
            {
                byte[] blob;
                try
                {
                    blob = Read(address, (int)size, key);
                }
                catch (SpaException)
                {
                    continue;
                }

                if (blob.Length >= 4 && blob.AsSpan(0, 4).SequenceEqual("XDBF"u8))
                {
                    return blob;
                }
            }

            throw new SpaException("the SPA resource does not decrypt with the retail or devkit key");
        }

        throw new SpaException($"no resource named {name}");
    }
}

/// <summary>An XDBF database: entries by (namespace, id). Namespaces: 1 metadata, 2 images, 3 strings.</summary>
public sealed class Xdbf
{
    private readonly Dictionary<(ushort Namespace, ulong Id), byte[]> _entries = [];

    public Xdbf(byte[] blob)
    {
        if (blob.Length < 24 || !blob.AsSpan(0, 4).SequenceEqual("XDBF"u8))
        {
            throw new SpaException("not an XDBF database");
        }

        var entryCount = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(8));
        var used = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(12));
        var freeCount = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(16));
        var dataStart = 24 + entryCount * 18 + freeCount * 8;
        for (var i = 0; i < used; i++)
        {
            var at = 24 + 18 * i;
            var ns = BinaryPrimitives.ReadUInt16BigEndian(blob.AsSpan(at));
            var id = BinaryPrimitives.ReadUInt64BigEndian(blob.AsSpan(at + 2));
            var offset = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(at + 10));
            var size = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(at + 14));
            _entries[(ns, id)] = blob.AsSpan((int)(dataStart + offset), (int)size).ToArray();
        }
    }

    private static ulong Magic(string text) => BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(text));

    public byte[]? Section(string magic) => _entries.GetValueOrDefault(((ushort)1, Magic(magic)));

    public byte[]? Image(ulong id) => _entries.GetValueOrDefault(((ushort)2, id));

    public List<int> Languages() => [.. _entries.Keys.Where(k => k.Namespace == 3).Select(k => (int)k.Id).Order()];

    public int DefaultLanguage() => Section("XSTC") is { } x ? (int)BinaryPrimitives.ReadUInt32BigEndian(x.AsSpan(12)) : 1;

    public Dictionary<int, string> Strings(int language)
    {
        var strings = new Dictionary<int, string>();
        if (_entries.GetValueOrDefault(((ushort)3, (ulong)language)) is not { } table || !table.AsSpan(0, 4).SequenceEqual("XSTR"u8))
        {
            return strings;
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(12));
        var at = 14;
        for (var i = 0; i < count; i++)
        {
            var id = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(at));
            var length = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(at + 2));
            strings[id] = Encoding.UTF8.GetString(table, at + 4, length);
            at += 4 + length;
        }

        return strings;
    }

    public List<(int Id, int Label, int Description, int Unachieved, uint Image, int Gamerscore, uint Flags)> Achievements()
    {
        var list = new List<(int, int, int, int, uint, int, uint)>();
        if (Section("XACH") is not { } x)
        {
            return list;
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(x.AsSpan(12));
        for (var i = 0; i < count; i++)
        {
            var at = x.AsSpan(14 + 0x24 * i);
            list.Add((BinaryPrimitives.ReadUInt16BigEndian(at), BinaryPrimitives.ReadUInt16BigEndian(at[2..]),
                BinaryPrimitives.ReadUInt16BigEndian(at[4..]), BinaryPrimitives.ReadUInt16BigEndian(at[6..]),
                BinaryPrimitives.ReadUInt32BigEndian(at[8..]), BinaryPrimitives.ReadUInt16BigEndian(at[12..]),
                BinaryPrimitives.ReadUInt32BigEndian(at[16..])));
        }

        return list;
    }
}

public sealed record TitleFile(string TitleId, string Version, string DefaultLanguage, Dictionary<string, string> Names, string? Icon);

public sealed record AchievementFile(int Id, string Name, string Description, string LockedDescription, int Gamerscore, bool Secret, string? Icon);

public static class SpaExtractor
{
    private static readonly Dictionary<int, string> LanguageCodes = new()
    {
        [1] = "en", [2] = "ja", [3] = "de", [4] = "fr", [5] = "es", [6] = "it", [7] = "ko", [8] = "zh-Hant",
        [9] = "pt", [10] = "zh-Hans", [11] = "pl", [12] = "ru",
    };

    private const int TitleStringId = 0x8000;
    private const ulong TitleImageId = 0x8000;
    private const uint ShowUnachieved = 0x8;

    /// <summary>
    /// Writes title.json, achievements.json and icons/ into a bundle folder
    /// (same files as Any360's title_metadata.py); returns the title's names
    /// and achievement count.
    /// </summary>
    public static (TitleFile Title, int Achievements) Extract(string xexPath, string folder)
    {
        var xex = new XexFile(File.ReadAllBytes(xexPath));
        var db = new Xdbf(xex.Spa());
        var defaultLanguage = db.DefaultLanguage();
        var tables = db.Languages().ToDictionary(l => l, db.Strings);
        var text = tables.GetValueOrDefault(defaultLanguage) ?? tables.Values.FirstOrDefault() ?? [];

        Directory.CreateDirectory(Path.Combine(folder, "icons", "achievements"));
        string? icon = null;
        if (db.Image(TitleImageId) is { } png)
        {
            File.WriteAllBytes(Path.Combine(folder, "icons", "title.png"), png);
            icon = "icons/title.png";
        }

        var v = xex.Version;
        var title = new TitleFile(
            xex.TitleId.ToString("X8"),
            $"{v >> 28}.{(v >> 24) & 0xF}.{(v >> 8) & 0xFFFF}.{v & 0xFF}",
            Code(defaultLanguage),
            tables.Where(t => t.Value.ContainsKey(TitleStringId)).ToDictionary(t => Code(t.Key), t => t.Value[TitleStringId]),
            icon);

        var achievements = new List<AchievementFile>();
        foreach (var a in db.Achievements())
        {
            string? achievementIcon = null;
            if (db.Image(a.Image) is { } image)
            {
                achievementIcon = $"icons/achievements/{a.Image}.png";
                File.WriteAllBytes(Path.Combine(folder, "icons", "achievements", $"{a.Image}.png"), image);
            }

            achievements.Add(new AchievementFile(a.Id, text.GetValueOrDefault(a.Label, ""), text.GetValueOrDefault(a.Description, ""),
                text.GetValueOrDefault(a.Unachieved, ""), a.Gamerscore, (a.Flags & ShowUnachieved) == 0, achievementIcon));
        }

        File.WriteAllBytes(Path.Combine(folder, "title.json"), NetVueJson.SerializeToUtf8Bytes(title));
        File.WriteAllBytes(Path.Combine(folder, "achievements.json"), NetVueJson.SerializeToUtf8Bytes(achievements));
        return (title, achievements.Count);
    }

    private static string Code(int language) => LanguageCodes.GetValueOrDefault(language, language.ToString());
}

public sealed class SpaException(string message) : Exception(message);
