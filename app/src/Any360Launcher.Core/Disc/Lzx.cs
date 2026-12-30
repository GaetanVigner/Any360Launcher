using System.Buffers.Binary;

namespace Any360Launcher.Core;

/// <summary>
/// LZX decoding (the Microsoft CAB/XEX format, no reset interval): the C# twin of Any360's
/// tools/title_metadata.py lzx_decompress, libmspack's behaviour — frames of 32 KB realigned on 16 bits,
/// the Intel E8 translation applied to the output only. An XEX with "normal" compression stores its image
/// this way.
/// </summary>
public static class Lzx
{
    private const int Frame = 0x8000;
    private const int TableBits = 10;
    private static readonly int[] PositionSlots = [30, 32, 34, 36, 38, 42, 50, 66, 98, 162, 290];
    private static readonly int[] ExtraBits = MakeExtraBits();
    private static readonly int[] PositionBase = MakePositionBase();

    private static int[] MakeExtraBits()
    {
        var bits = new int[290];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = Math.Min(17, Math.Max(0, i / 2 - 1));
        }

        return bits;
    }

    private static int[] MakePositionBase()
    {
        var bases = new int[290];
        for (var i = 1; i < bases.Length; i++)
        {
            bases[i] = bases[i - 1] + (1 << ExtraBits[i - 1]);
        }

        return bases;
    }

    private sealed class Huffman
    {
        public readonly bool Empty;
        public readonly int MaxLength;
        public readonly int[] First = [];
        public readonly List<int>[] Symbols = [];
        public readonly int[] Table = [];

        public Huffman(ReadOnlySpan<int> lengths, bool allowEmpty = false)
        {
            var max = 0;
            foreach (var l in lengths)
            {
                max = Math.Max(max, l);
            }

            Empty = max == 0;
            if (Empty)
            {
                if (allowEmpty)
                {
                    return;
                }

                throw new SpaException("LZX: empty Huffman tree");
            }

            MaxLength = max;
            Symbols = new List<int>[max + 1];
            for (var i = 0; i <= max; i++)
            {
                Symbols[i] = [];
            }

            for (var sym = 0; sym < lengths.Length; sym++)
            {
                if (lengths[sym] > 0)
                {
                    Symbols[lengths[sym]].Add(sym);
                }
            }

            First = new int[max + 2];
            Table = new int[1 << TableBits];
            Array.Fill(Table, -1);
            long code = 0;
            for (var length = 1; length <= max; length++)
            {
                First[length] = (int)code;
                foreach (var sym in Symbols[length])
                {
                    if (length <= TableBits)
                    {
                        var shift = TableBits - length;
                        var start = (int)(code << shift);
                        for (var i = start; i < start + (1 << shift); i++)
                        {
                            Table[i] = (sym << 8) | length;
                        }
                    }

                    code++;
                }

                code <<= 1;
            }

            if (code >> 1 != 1L << max)
            {
                throw new SpaException("LZX: incomplete Huffman tree");
            }
        }
    }

    /// <summary>libmspack's MSB-first bit reader over 16-bit little-endian words (zeros past the end).</summary>
    private sealed class Bits(byte[] data)
    {
        public readonly byte[] Data = data;
        public int Position;
        public ulong Buffer;
        public int Left;

        public void Ensure(int n)
        {
            while (Left < n)
            {
                var p = Position;
                if (p >= Data.Length + 4)
                {
                    throw new SpaException("LZX stream ends early");
                }

                var word = (p < Data.Length ? Data[p] : 0) | ((p + 1 < Data.Length ? Data[p + 1] : 0) << 8);
                Position = p + 2;
                Buffer = (Buffer << 16) | (uint)word;
                Left += 16;
            }
        }

        public int Read(int n)
        {
            if (n == 0)
            {
                return 0;
            }

            Ensure(n);
            Left -= n;
            var value = (int)(Buffer >> Left);
            Buffer &= (1UL << Left) - 1;
            return value;
        }

        public int Symbol(Huffman tree)
        {
            Ensure(16);
            var entry = tree.Table[(int)(Buffer >> (Left - TableBits)) & ((1 << TableBits) - 1)];
            if (entry >= 0)
            {
                Left -= entry & 0xFF;
                Buffer &= (1UL << Left) - 1;
                return entry >> 8;
            }

            for (var length = TableBits + 1; length <= tree.MaxLength; length++)
            {
                var code = (long)(Buffer >> (Left - length));
                var index = code - tree.First[length];
                if (index >= 0 && index < tree.Symbols[length].Count)
                {
                    Left -= length;
                    Buffer &= (1UL << Left) - 1;
                    return tree.Symbols[length][(int)index];
                }
            }

            throw new SpaException("LZX: bad Huffman code");
        }
    }

    private static void Lengths(Bits bits, int[] lengths, int first, int last)
    {
        var pre = new int[20];
        for (var i = 0; i < 20; i++)
        {
            pre[i] = bits.Read(4);
        }

        var pretree = new Huffman(pre);
        var x = first;
        while (x < last)
        {
            var z = bits.Symbol(pretree);
            if (z == 17)
            {
                var run = bits.Read(4) + 4;
                Array.Fill(lengths, 0, x, Math.Min(run, lengths.Length - x));
                x += run;
            }
            else if (z == 18)
            {
                var run = bits.Read(5) + 20;
                Array.Fill(lengths, 0, x, Math.Min(run, lengths.Length - x));
                x += run;
            }
            else if (z == 19)
            {
                var run = bits.Read(1) + 4;
                z = bits.Symbol(pretree);
                var value = ((lengths[x] - z) % 17 + 17) % 17;
                Array.Fill(lengths, value, x, Math.Min(run, lengths.Length - x));
                x += run;
            }
            else
            {
                lengths[x] = ((lengths[x] - z) % 17 + 17) % 17;
                x++;
            }
        }
    }

    /// <summary>
    /// An LZX stream of <paramref name="outLength"/> bytes, decoded whole or, with <paramref name="upto"/>,
    /// frame by frame until that many bytes are out (the result is then cut there).
    /// </summary>
    public static byte[] Decompress(byte[] data, int windowBits, int outLength, int? upto = null)
    {
        if (windowBits is < 15 or > 21)
        {
            throw new SpaException($"LZX window of 2^{windowBits} bytes");
        }

        var windowSize = 1 << windowBits;
        var numMain = 256 + (PositionSlots[windowBits - 15] << 3);
        var bits = new Bits(data);
        var output = new byte[outLength];
        var posn = 0;
        int r0 = 1, r1 = 1, r2 = 1;
        var mainLengths = new int[numMain + 64];
        var lengthLengths = new int[249 + 64];
        Huffman? main = null, length = null, aligned = null;
        var blockType = 0;
        int blockLength = 0, blockRemaining = 0;
        var intelSize = 0;
        var intelStarted = false;
        if (bits.Read(1) != 0)
        {
            var high = bits.Read(16);
            intelSize = (high << 16) | bits.Read(16);
        }

        var intelFrames = new List<(int Start, int End)>();
        var offset = 0;
        var stop = upto is { } u ? Math.Min(u, outLength) : outLength;
        while (offset < stop)
        {
            var frameSize = Math.Min(Frame, outLength - offset);
            var frameEnd = offset + frameSize;
            while (posn < frameEnd)
            {
                if (blockRemaining == 0)
                {
                    if (blockType == 3 && (blockLength & 1) != 0)
                    {
                        bits.Position++;
                    }

                    blockType = bits.Read(3);
                    var high = bits.Read(16);
                    blockRemaining = blockLength = (high << 8) | bits.Read(8);
                    if (blockType == 2)
                    {
                        var a = new int[8];
                        for (var i = 0; i < 8; i++)
                        {
                            a[i] = bits.Read(3);
                        }

                        aligned = new Huffman(a);
                    }

                    if (blockType is 1 or 2)
                    {
                        Lengths(bits, mainLengths, 0, 256);
                        Lengths(bits, mainLengths, 256, numMain);
                        main = new Huffman(mainLengths.AsSpan(0, numMain));
                        if (mainLengths[0xE8] != 0)
                        {
                            intelStarted = true;
                        }

                        Lengths(bits, lengthLengths, 0, 249);
                        length = new Huffman(lengthLengths.AsSpan(0, 249), allowEmpty: true);
                    }
                    else if (blockType == 3)
                    {
                        intelStarted = true;
                        if (bits.Left == 0)
                        {
                            bits.Ensure(16);
                        }

                        bits.Left = 0;
                        bits.Buffer = 0;
                        if (bits.Position + 12 > bits.Data.Length)
                        {
                            throw new SpaException("LZX stream ends early");
                        }

                        r0 = (int)BinaryPrimitives.ReadUInt32LittleEndian(bits.Data.AsSpan(bits.Position));
                        r1 = (int)BinaryPrimitives.ReadUInt32LittleEndian(bits.Data.AsSpan(bits.Position + 4));
                        r2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(bits.Data.AsSpan(bits.Position + 8));
                        bits.Position += 12;
                    }
                    else
                    {
                        throw new SpaException($"LZX block type {blockType}");
                    }
                }

                var run = Math.Min(blockRemaining, frameEnd - posn);
                blockRemaining -= run;
                if (blockType == 3)
                {
                    if (bits.Position + run > bits.Data.Length)
                    {
                        throw new SpaException("LZX stream ends early");
                    }

                    bits.Data.AsSpan(bits.Position, run).CopyTo(output.AsSpan(posn));
                    bits.Position += run;
                    posn += run;
                    continue;
                }

                var end = posn + run;
                var isAligned = blockType == 2;
                while (posn < end)
                {
                    var sym = bits.Symbol(main!);
                    if (sym < 256)
                    {
                        output[posn++] = (byte)sym;
                        continue;
                    }

                    sym -= 256;
                    var matchLength = sym & 7;
                    if (matchLength == 7)
                    {
                        if (length!.Empty)
                        {
                            throw new SpaException("LZX length symbol with an empty length tree");
                        }

                        matchLength += bits.Symbol(length);
                    }

                    matchLength += 2;
                    var slot = sym >> 3;
                    int matchOffset;
                    if (slot == 0)
                    {
                        matchOffset = r0;
                    }
                    else if (slot == 1)
                    {
                        matchOffset = r1;
                        r1 = r0;
                        r0 = matchOffset;
                    }
                    else if (slot == 2)
                    {
                        matchOffset = r2;
                        r2 = r0;
                        r0 = matchOffset;
                    }
                    else
                    {
                        var extra = slot >= 36 ? 17 : ExtraBits[slot];
                        matchOffset = PositionBase[slot] - 2;
                        if (extra >= 3 && isAligned)
                        {
                            if (extra > 3)
                            {
                                matchOffset += bits.Read(extra - 3) << 3;
                            }

                            matchOffset += bits.Symbol(aligned!);
                        }
                        else if (extra > 0)
                        {
                            matchOffset += bits.Read(extra);
                        }

                        r2 = r1;
                        r1 = r0;
                        r0 = matchOffset;
                    }

                    var src = posn - matchOffset;
                    if (src < 0 || matchOffset > windowSize)
                    {
                        throw new SpaException("LZX match before the start of the output");
                    }

                    if (posn + matchLength > outLength)
                    {
                        throw new SpaException("LZX match past the end of the output");
                    }

                    if (matchOffset >= matchLength)
                    {
                        output.AsSpan(src, matchLength).CopyTo(output.AsSpan(posn));
                    }
                    else
                    {
                        for (var i = 0; i < matchLength; i++)
                        {
                            output[posn + i] = output[src + i];
                        }
                    }

                    posn += matchLength;
                }

                if (posn > end)
                {
                    var over = posn - end;
                    if (over > blockRemaining)
                    {
                        throw new SpaException("LZX match runs past its block");
                    }

                    blockRemaining -= over;
                }
            }

            if (posn != frameEnd)
            {
                throw new SpaException("LZX match crosses a frame");
            }

            if (bits.Left > 0)
            {
                bits.Ensure(16);
            }

            if ((bits.Left & 15) != 0)
            {
                bits.Read(bits.Left & 15);
            }

            if (intelStarted && intelSize != 0 && offset / Frame < 32768 && frameSize > 10)
            {
                intelFrames.Add((offset, frameEnd));
            }

            offset = frameEnd;
        }

        if (intelFrames.Count == 0)
        {
            return output.AsSpan(0, stop).ToArray();
        }

        var result = output.AsSpan(0, offset).ToArray();
        foreach (var (start, frameStop) in intelFrames)
        {
            var cur = start;
            var i = start;
            while (i < frameStop - 10)
            {
                if (result[i] != 0xE8)
                {
                    i++;
                    cur++;
                    continue;
                }

                var absolute = BinaryPrimitives.ReadInt32LittleEndian(output.AsSpan(i + 1));
                if (absolute >= -cur && absolute < intelSize)
                {
                    var relative = absolute >= 0 ? absolute - cur : absolute + intelSize;
                    BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(i + 1), relative);
                }

                i += 5;
                cur += 5;
            }
        }

        return result.AsSpan(0, stop).ToArray();
    }
}
