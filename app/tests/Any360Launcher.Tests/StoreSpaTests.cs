using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Any360Launcher.Core;
using Store;

namespace Any360Launcher.Tests;

/// <summary>The C# SPA reader: synthetic XEX/XDBF, encrypted like a retail one; and the real titles of this machine when present.</summary>
public sealed class StoreSpaTests
{
    private static readonly byte[] Png = [0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3];

    // ---- builders -------------------------------------------------------------------

    private static byte[] Section(string magic, byte[] body)
    {
        var header = new byte[12];
        Encoding.ASCII.GetBytes(magic).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), (uint)body.Length);
        return [.. header, .. body];
    }

    private static byte[] Strings(params (int Id, string Text)[] strings)
    {
        var body = new List<byte>();
        body.AddRange(U16((ushort)strings.Length));
        foreach (var (id, text) in strings)
        {
            var raw = Encoding.UTF8.GetBytes(text);
            body.AddRange(U16((ushort)id));
            body.AddRange(U16((ushort)raw.Length));
            body.AddRange(raw);
        }

        return Section("XSTR", [.. body]);
    }

    private static byte[] U16(ushort v) => [(byte)(v >> 8), (byte)v];

    private static byte[] U32(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private static byte[] Achievements(params (int Id, int Label, int Desc, int Locked, uint Image, int Score, uint Flags)[] rows)
    {
        var body = new List<byte>(U16((ushort)rows.Length));
        foreach (var r in rows)
        {
            body.AddRange(U16((ushort)r.Id));
            body.AddRange(U16((ushort)r.Label));
            body.AddRange(U16((ushort)r.Desc));
            body.AddRange(U16((ushort)r.Locked));
            body.AddRange(U32(r.Image));
            body.AddRange(U16((ushort)r.Score));
            body.AddRange(U16(0));
            body.AddRange(U32(r.Flags));
            body.AddRange(new byte[16]);
        }

        return Section("XACH", [.. body]);
    }

    private static ulong Magic(string m) => BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(m));

    public static byte[] Xdbf(params (ushort Ns, ulong Id, byte[] Data)[] entries)
    {
        var table = new List<byte>();
        var data = new List<byte>();
        foreach (var (ns, id, blob) in entries)
        {
            table.AddRange(U16(ns));
            var idBytes = new byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(idBytes, id);
            table.AddRange(idBytes);
            table.AddRange(U32((uint)data.Count));
            table.AddRange(U32((uint)blob.Length));
            data.AddRange(blob);
        }

        var header = new List<byte>(Encoding.ASCII.GetBytes("XDBF"));
        foreach (var v in new uint[] { 0x10000, (uint)entries.Length, (uint)entries.Length, 0, 0 })
        {
            header.AddRange(U32(v));
        }

        return [.. header, .. table, .. data];
    }

    public static byte[] DemoSpa() => Xdbf(
        (1, Magic("XSTC"), Section("XSTC", U32(1))),
        (1, Magic("XACH"), Achievements((1, 10, 11, 12, 5, 20, 0x8), (2, 13, 14, 15, 6, 30, 0))),
        (2, 0x8000, [.. Png, 9]),
        (2, 5, [.. Png, 5]),
        (3, 1, Strings((0x8000, "Demo\u2122"), (10, "First"), (11, "Do it"), (12, "Do it first"), (13, "Hidden"), (14, "Shh"), (15, "Secret"))),
        (3, 4, Strings((0x8000, "DÃ©mo"))));

    /// <summary>A retail-style XEX2: image AES-128-CBC encrypted, basic compression with a zero run before the SPA.</summary>
    public static byte[] Xex(byte[] spa, uint titleId = 0x4D5307DC, bool encrypted = true)
    {
        const uint load = 0x82000000;
        const int spaAt = 0x200;
        var image = new byte[spaAt + spa.Length + (16 - (spaAt + spa.Length) % 16) % 16];
        spa.CopyTo(image, spaAt);
        // Runs: 0x100 data, 0x100 zeros (they are zeros), the rest data.
        var stream = image[..0x100].Concat(image[spaAt..]).ToArray();
        var fileKey = RandomNumberGenerator.GetBytes(16);
        if (encrypted)
        {
            using var aes = Aes.Create();
            aes.Key = XexFile.RetailKey;
            var session = aes.DecryptEcb(fileKey, PaddingMode.None);
            aes.Key = session;
            stream = aes.EncryptCbc(stream, new byte[16], PaddingMode.None);
        }

        var header = new byte[0x600];
        "XEX2"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x08), 0x600);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x10), 0x300);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x14), 3);
        var at = 0x40;
        void Header(int index, uint key, byte[] blob)
        {
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x18 + 8 * index), key);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x1C + 8 * index), (uint)at);
            blob.CopyTo(header, at);
            at += blob.Length;
        }

        var dataAfter = (uint)(image.Length - spaAt);
        Header(0, 0x000003FF, [.. U32(8 + 16), .. U16((ushort)(encrypted ? 1 : 0)), .. U16(1), .. U32(0x100), .. U32(0x100), .. U32(dataAfter), .. U32(0)]);
        Header(1, 0x000002FF, [.. U32(4 + 16), .. Encoding.ASCII.GetBytes(titleId.ToString("X8")), .. U32(load + spaAt), .. U32((uint)spa.Length)]);
        Header(2, 0x00040006, [.. U32(0), .. U32(0x10000001), .. U32(0), .. U32(titleId), 0, 0, 1, 1, .. U32(0)]);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x300 + 0x110), load);
        fileKey.CopyTo(header, 0x300 + 0x150);
        return [.. header, .. stream];
    }

    /// <summary>
    /// An LZX stream of uncompressed blocks (block type 3), one per 32 KB frame: the format's header bit, the block
    /// header (3 + 24 bits), realignment on 16 bits, R0..R2 and the raw bytes (a pad byte after an odd length).
    /// </summary>
    public static byte[] LzxStored(byte[] data)
    {
        var output = new List<byte>();
        ulong acc = 0;
        var count = 0;
        void Put(int value, int bits)
        {
            acc = (acc << bits) | (uint)value;
            count += bits;
            while (count >= 16)
            {
                var word = (int)(acc >> (count - 16)) & 0xFFFF;
                output.Add((byte)word);
                output.Add((byte)(word >> 8));
                count -= 16;
                acc &= (1UL << count) - 1;
            }
        }

        void Align()
        {
            if (count > 0)
            {
                Put(0, 16 - count);
            }
        }

        Put(0, 1); // no Intel E8 translation
        for (var at = 0; at < data.Length; at += 0x8000)
        {
            var size = Math.Min(0x8000, data.Length - at);
            Put(3, 3);
            Put(size >> 8, 16);
            Put(size & 0xFF, 8);
            Align();
            output.AddRange(U32Le(1));
            output.AddRange(U32Le(1));
            output.AddRange(U32Le(1));
            output.AddRange(data.AsSpan(at, size).ToArray());
            if ((size & 1) != 0)
            {
                output.Add(0);
            }
        }

        return [.. output];
    }

    private static byte[] U32Le(uint v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)];

    /// <summary>An XEX2 with "normal" (LZX) compression: the image LZX-coded, in SHA-1-chained blocks, encrypted or not.</summary>
    public static byte[] LzxXex(byte[] spa, uint titleId = 0x4D5307DC, bool encrypted = true)
    {
        const uint load = 0x82000000;
        const int spaAt = 0x9000; // past the first 32 KB frame
        var image = new byte[spaAt + spa.Length + 0x40];
        for (var i = 0; i < spaAt; i++)
        {
            image[i] = (byte)(i * 7);
        }

        spa.CopyTo(image, spaAt);
        var lzx = LzxStored(image);
        // Two blocks: each 24 bytes (next size, next SHA-1), then chunks (u16 size + bytes), a zero size ending it.
        byte[] Block(byte[] payload, uint nextSize, byte[] nextHash)
        {
            var b = new List<byte>(U32(nextSize));
            b.AddRange(nextHash);
            for (var at = 0; at < payload.Length; at += 0x7000)
            {
                var n = Math.Min(0x7000, payload.Length - at);
                b.AddRange(U16((ushort)n));
                b.AddRange(payload.AsSpan(at, n).ToArray());
            }

            b.AddRange(U16(0));
            while (b.Count % 16 != 0)
            {
                b.Add(0);
            }

            return [.. b];
        }

        var half = lzx.Length / 2;
        var second = Block(lzx[half..], 0, new byte[20]);
        var first = Block(lzx[..half], (uint)second.Length, SHA1.HashData(second));
        var stream = first.Concat(second).ToArray();
        var fileKey = RandomNumberGenerator.GetBytes(16);
        if (encrypted)
        {
            using var aes = Aes.Create();
            aes.Key = XexFile.RetailKey;
            var session = aes.DecryptEcb(fileKey, PaddingMode.None);
            aes.Key = session;
            stream = aes.EncryptCbc(stream, new byte[16], PaddingMode.None);
        }

        var header = new byte[0x600];
        "XEX2"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x08), 0x600);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x10), 0x300);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x14), 3);
        var at = 0x40;
        void Header(int index, uint key, byte[] blob)
        {
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x18 + 8 * index), key);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x1C + 8 * index), (uint)at);
            blob.CopyTo(header, at);
            at += blob.Length;
        }

        Header(0, 0x000003FF, [.. U32(36), .. U16((ushort)(encrypted ? 1 : 0)), .. U16(2), .. U32(0x8000), .. U32((uint)first.Length), .. SHA1.HashData(first)]);
        Header(1, 0x000002FF, [.. U32(4 + 16), .. Encoding.ASCII.GetBytes(titleId.ToString("X8")), .. U32(load + spaAt), .. U32((uint)spa.Length)]);
        Header(2, 0x00040006, [.. U32(0), .. U32(0x10000001), .. U32(0), .. U32(titleId), 0, 0, 1, 1, .. U32(0)]);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x300 + 0x004), (uint)image.Length);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x300 + 0x110), load);
        fileKey.CopyTo(header, 0x300 + 0x150);
        return [.. header, .. stream];
    }

    // ---- tests ----------------------------------------------------------------------

    [Fact]
    public void Lzx_decodes_stored_blocks_across_frames()
    {
        var data = new byte[0x8000 + 0x123];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 31 + 7);
        }

        Assert.Equal(data, Lzx.Decompress(LzxStored(data), 15, data.Length));
        Assert.Equal(data[..0x10], Lzx.Decompress(LzxStored(data), 15, data.Length, upto: 0x10));
        Assert.Throws<SpaException>(() => Lzx.Decompress(LzxStored(data)[..100], 15, data.Length));
        Assert.Throws<SpaException>(() => Lzx.Decompress(LzxStored(data), 14, data.Length));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_the_spa_of_an_lzx_xex(bool encrypted)
    {
        var spa = DemoSpa();
        var bytes = LzxXex(spa, encrypted: encrypted);
        Assert.Equal(spa, new XexFile(bytes).Spa());
        bytes[^20] ^= 1; // the second block no longer matches its hash
        Assert.Throws<SpaException>(() => new XexFile(bytes).Spa());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_the_spa_of_an_encrypted_or_plain_xex_across_a_zero_run(bool encrypted)
    {
        var spa = DemoSpa();
        var xex = new XexFile(Xex(spa, encrypted: encrypted));
        Assert.Equal(0x4D5307DCu, xex.TitleId);
        Assert.Equal(spa, xex.Spa());
    }

    [Fact]
    public void Extract_writes_the_same_files_as_any360_tools()
    {
        var folder = TestEnvironment.NewFolder("bundle");
        var xexPath = Path.Combine(folder, "default.xex");
        File.WriteAllBytes(xexPath, Xex(DemoSpa()));

        var (title, count) = SpaExtractor.Extract(xexPath, folder);

        Assert.Equal(2, count);
        Assert.Equal("4D5307DC", title.TitleId);
        Assert.Equal(new Dictionary<string, string> { ["en"] = "Demo\u2122", ["fr"] = "DÃ©mo" }, title.Names);
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "achievements.json")));
        var first = json.RootElement[0];
        Assert.Equal("First", first.GetProperty("name").GetString());
        Assert.Equal("Do it first", first.GetProperty("lockedDescription").GetString());
        Assert.False(first.GetProperty("secret").GetBoolean());
        Assert.True(json.RootElement[1].GetProperty("secret").GetBoolean());
        Assert.Equal("icons/achievements/5.png", first.GetProperty("icon").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement[1].GetProperty("icon").ValueKind); // image 6 missing
        Assert.True(File.Exists(Path.Combine(folder, "icons", "title.png")));
    }

    [Fact]
    public void Errors_say_what_is_wrong()
    {
        Assert.Throws<SpaException>(() => new XexFile(Encoding.ASCII.GetBytes("MZ not a xex at all......")));
        var xex = new XexFile(Xex(DemoSpa(), titleId: 0x12345678));
        Assert.Equal(0x12345678u, xex.TitleId);
        Assert.Throws<SpaException>(() => new Xdbf([1, 2, 3, 4]));
    }

    /// <summary>The four titles of this machine, against what Any360's Python step wrote (skipped elsewhere).</summary>
    [Theory]
    [InlineData("crackdown", "F:/Crackdown/Crackdown-v0.4.0-windows-x64/game/default.xex")]
    [InlineData("simpsons", "F:/The simpsons/recomp/gamedata/default.xex")]
    [InlineData("codbo", "F:/COD BO/game/default.xex")]
    [InlineData("tdu", "F:/TDU/game/default.xex")]
    [InlineData("farcry3", "F:/FarCry3/game/default.xex")] // LZX ("normal" compression)
    public void Matches_any360_on_the_real_titles(string id, string xexPath)
    {
        var reference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Any360", "titles", id);
        if (!File.Exists(xexPath) || !File.Exists(Path.Combine(reference, "achievements.json")))
        {
            return; // not this machine
        }

        var folder = TestEnvironment.NewFolder(id);
        var (title, count) = SpaExtractor.Extract(xexPath, folder);

        using var expectedTitle = JsonDocument.Parse(File.ReadAllText(Path.Combine(reference, "title.json")));
        Assert.Equal(expectedTitle.RootElement.GetProperty("titleId").GetString(), title.TitleId);
        Assert.Equal(expectedTitle.RootElement.GetProperty("version").GetString(), title.Version);
        foreach (var name in expectedTitle.RootElement.GetProperty("names").EnumerateObject())
        {
            Assert.Equal(name.Value.GetString(), title.Names[name.Name]);
        }

        using var expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(reference, "achievements.json")));
        using var actual = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "achievements.json")));
        Assert.Equal(expected.RootElement.GetArrayLength(), count);
        for (var i = 0; i < count; i++)
        {
            foreach (var field in new[] { "id", "name", "description", "lockedDescription", "gamerscore", "secret", "icon" })
            {
                Assert.Equal(expected.RootElement[i].GetProperty(field).ToString(), actual.RootElement[i].GetProperty(field).ToString());
            }
        }

        foreach (var icon in Directory.EnumerateFiles(Path.Combine(reference, "icons"), "*.png", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(reference, icon);
            Assert.Equal(File.ReadAllBytes(icon), File.ReadAllBytes(Path.Combine(folder, relative)));
        }
    }
}
