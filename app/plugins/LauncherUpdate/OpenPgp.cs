using System.Security.Cryptography;
using System.Text;

namespace LauncherUpdate;

/// <summary>
/// Just enough OpenPGP (RFC 4880 / 9580) to check the release's
/// <c>SHA256SUMS.asc</c>: an ASCII-armored detached v4 signature of a binary
/// document (class 0x00), EdDSA over Ed25519 (algorithm 22), SHA-256 or
/// SHA-512, by one v4 Ed25519 public key. Everything else is refused: this is
/// a verifier for one known key, not a general OpenPGP implementation.
/// </summary>
public static class OpenPgp
{
    /// <summary>OID 1.3.6.1.4.1.11591.15.1 (Ed25519, "legacy" EdDSA encoding).</summary>
    private static readonly byte[] Ed25519Oid = [0x2B, 0x06, 0x01, 0x04, 0x01, 0xDA, 0x47, 0x0F, 0x01];

    /// <summary>A v4 Ed25519 key: its 32-byte point and its fingerprint (40 upper-case hex digits).</summary>
    public sealed record PublicKey(byte[] Point, string Fingerprint);

    /// <summary>The first public key packet of an armored public key block, or null if it is not a v4 Ed25519 key.</summary>
    public static PublicKey? ReadPublicKey(string armored)
    {
        var data = Dearmor(armored);
        if (data is null)
        {
            return null;
        }

        foreach (var (tag, body) in Packets(data))
        {
            if (tag != 6)
            {
                continue;
            }

            // version 4, created (4), algorithm 22, OID, MPI of 0x40 ‖ point.
            if (body.Length < 6 || body[0] != 4 || body[5] != 22)
            {
                return null;
            }

            var at = 6;
            int oidLength = body[at++];
            if (at + oidLength > body.Length || !body.AsSpan(at, oidLength).SequenceEqual(Ed25519Oid))
            {
                return null;
            }

            at += oidLength;
            if (ReadMpi(body, ref at) is not { Length: 33 } mpi || mpi[0] != 0x40)
            {
                return null;
            }

            var hashed = new byte[3 + body.Length];
            hashed[0] = 0x99;
            hashed[1] = (byte)(body.Length >> 8);
            hashed[2] = (byte)body.Length;
            body.CopyTo(hashed, 3);
            return new PublicKey(mpi[1..], Convert.ToHexString(SHA1.HashData(hashed)));
        }

        return null;
    }

    /// <summary>True when <paramref name="armoredSignature"/> is a valid detached signature of <paramref name="document"/> by <paramref name="key"/>.</summary>
    public static bool VerifyDetached(byte[] document, string armoredSignature, PublicKey key)
    {
        var data = Dearmor(armoredSignature);
        if (data is null)
        {
            return false;
        }

        foreach (var (tag, body) in Packets(data))
        {
            if (tag == 2 && VerifySignaturePacket(document, body, key))
            {
                return true;
            }
        }

        return false;
    }

    private static bool VerifySignaturePacket(byte[] document, byte[] body, PublicKey key)
    {
        // v4: version, class, public-key algorithm, hash algorithm, hashed subpackets (2-byte length).
        if (body.Length < 6 || body[0] != 4 || body[1] != 0x00 || body[2] != 22)
        {
            return false;
        }

        var hashAlgorithm = body[3];
        if (hashAlgorithm is not (8 or 10))
        {
            return false;
        }

        var hashedLength = (body[4] << 8) | body[5];
        var trailerStart = 6 + hashedLength;
        if (trailerStart + 2 > body.Length)
        {
            return false;
        }

        var unhashedLength = (body[trailerStart] << 8) | body[trailerStart + 1];
        var at = trailerStart + 2 + unhashedLength;
        if (at + 2 > body.Length)
        {
            return false;
        }

        var left16 = body.AsSpan(at, 2).ToArray();
        at += 2;
        if (ReadMpi(body, ref at) is not { } r || ReadMpi(body, ref at) is not { } s || r.Length > 32 || s.Length > 32)
        {
            return false;
        }

        // Hashed: the document, the signature's version..hashed subpackets, then 0x04 0xFF and that length (4 bytes).
        using var hash = IncrementalHash.CreateHash(hashAlgorithm == 8 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA512);
        hash.AppendData(document);
        hash.AppendData(body, 0, trailerStart);
        hash.AppendData([0x04, 0xFF, (byte)(trailerStart >> 24), (byte)(trailerStart >> 16), (byte)(trailerStart >> 8), (byte)trailerStart]);
        var digest = hash.GetHashAndReset();
        if (digest[0] != left16[0] || digest[1] != left16[1])
        {
            return false;
        }

        var signature = new byte[64];
        r.CopyTo(signature, 32 - r.Length);
        s.CopyTo(signature, 64 - s.Length);
        return Ed25519.Verify(key.Point, digest, signature);
    }

    /// <summary>A multiprecision integer: 2-byte bit count, then the big-endian bytes.</summary>
    private static byte[]? ReadMpi(byte[] data, ref int at)
    {
        if (at + 2 > data.Length)
        {
            return null;
        }

        var bits = (data[at] << 8) | data[at + 1];
        var length = (bits + 7) / 8;
        at += 2;
        if (at + length > data.Length)
        {
            return null;
        }

        var value = data.AsSpan(at, length).ToArray();
        at += length;
        return value;
    }

    /// <summary>The packets of a binary OpenPGP message: (tag, body). Stops at the first malformed header.</summary>
    internal static IEnumerable<(int Tag, byte[] Body)> Packets(byte[] data)
    {
        var at = 0;
        while (at < data.Length)
        {
            var header = data[at++];
            if ((header & 0x80) == 0)
            {
                yield break;
            }

            int tag;
            long length;
            if ((header & 0x40) != 0)
            {
                // New format: one-, two- or five-octet length (partial lengths are not used by detached signatures).
                tag = header & 0x3F;
                if (at >= data.Length)
                {
                    yield break;
                }

                int first = data[at++];
                if (first < 192)
                {
                    length = first;
                }
                else if (first < 224)
                {
                    if (at >= data.Length)
                    {
                        yield break;
                    }

                    length = ((first - 192) << 8) + data[at++] + 192;
                }
                else if (first == 255)
                {
                    if (at + 4 > data.Length)
                    {
                        yield break;
                    }

                    length = ((long)data[at] << 24) | ((long)data[at + 1] << 16) | ((long)data[at + 2] << 8) | data[at + 3];
                    at += 4;
                }
                else
                {
                    yield break;
                }
            }
            else
            {
                // Old format: the length type is in the header's two low bits.
                tag = (header >> 2) & 0x0F;
                var size = (header & 3) switch { 0 => 1, 1 => 2, 2 => 4, _ => 0 };
                if (size == 0 || at + size > data.Length)
                {
                    yield break;
                }

                length = 0;
                for (var i = 0; i < size; i++)
                {
                    length = (length << 8) | data[at++];
                }
            }

            if (length < 0 || at + length > data.Length)
            {
                yield break;
            }

            yield return (tag, data.AsSpan(at, (int)length).ToArray());
            at += (int)length;
        }
    }

    /// <summary>The bytes of an ASCII-armored block, its CRC-24 checked when present; null if it is not one.</summary>
    internal static byte[]? Dearmor(string armored)
    {
        var lines = armored.Replace("\r", "").Split('\n');
        var begin = Array.FindIndex(lines, l => l.StartsWith("-----BEGIN PGP ", StringComparison.Ordinal));
        if (begin < 0)
        {
            return null;
        }

        var at = begin + 1;
        // Armor headers ("Version: …", "Comment: …") end with an empty line.
        while (at < lines.Length && lines[at].Contains(':') && !lines[at].StartsWith("-----", StringComparison.Ordinal))
        {
            at++;
        }

        var body = new StringBuilder();
        string? checksum = null;
        for (; at < lines.Length; at++)
        {
            var line = lines[at].Trim();
            if (line.StartsWith("-----END PGP ", StringComparison.Ordinal))
            {
                break;
            }

            if (line.StartsWith('=') && line.Length == 5)
            {
                checksum = line[1..];
            }
            else
            {
                body.Append(line);
            }
        }

        if (at >= lines.Length)
        {
            return null;
        }

        try
        {
            var data = Convert.FromBase64String(body.ToString());
            if (checksum is not null)
            {
                var expected = Convert.FromBase64String(checksum);
                var crc = Crc24(data);
                if (expected.Length != 3 || expected[0] != (byte)(crc >> 16) || expected[1] != (byte)(crc >> 8) || expected[2] != (byte)crc)
                {
                    return null;
                }
            }

            return data;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static int Crc24(byte[] data)
    {
        var crc = 0xB704CE;
        foreach (var b in data)
        {
            crc ^= b << 16;
            for (var i = 0; i < 8; i++)
            {
                crc <<= 1;
                if ((crc & 0x1000000) != 0)
                {
                    crc ^= 0x1864CFB;
                }
            }
        }

        return crc & 0xFFFFFF;
    }
}
