namespace Gift.Core.Encoding;

/// <summary>
/// GIF-flavoured LZW compressor (variable-length codes up to 12 bits). This is a port of the
/// compress(1)-derived encoder that most GIF writers use (e.g. Kevin Weiner's AnimatedGifEncoder), with
/// open-addressing hashing of (prefix, suffix) pairs.
/// </summary>
internal sealed class LzwEncoder
{
    private const int MaxBits = 12;
    private const int MaxMaxCode = 1 << MaxBits;
    private const int HashSize = 5003; // 80% occupancy for 4096 codes

    // For HashSize 5003 the classic hash shift is 4: (suffix << 4) ^ prefix stays below 4096 < HashSize.
    private const int HashShift = 4;

    private static readonly int[] Masks =
    [
        0x0000, 0x0001, 0x0003, 0x0007, 0x000F, 0x001F, 0x003F, 0x007F, 0x00FF,
        0x01FF, 0x03FF, 0x07FF, 0x0FFF, 0x1FFF, 0x3FFF, 0x7FFF, 0xFFFF,
    ];

    private readonly int[] _hashTable = new int[HashSize];
    private readonly int[] _codeTable = new int[HashSize];
    private readonly byte[] _packet = new byte[256];

    private ByteBuffer _output = null!;
    private int _bitCount;
    private int _maxCode;
    private int _initBits;
    private int _clearCode;
    private int _endCode;
    private int _freeEntry;
    private bool _clearFlag;
    private int _accumulator;
    private int _accumulatorBits;
    private int _packetLength;

    /// <summary>
    /// Writes the LZW minimum code size byte, the compressed data as sub-blocks, and the block terminator.
    /// </summary>
    /// <param name="indices">Palette indices, each below <c>1 &lt;&lt; colorBits</c>.</param>
    /// <param name="colorBits">Bits per pixel of the color table (1..8).</param>
    public void Encode(ReadOnlySpan<byte> indices, int colorBits, ByteBuffer output)
    {
        int minCodeSize = Math.Max(2, colorBits);
        output.Write((byte)minCodeSize);
        _output = output;
        Compress(indices, minCodeSize + 1);
        output.Write(0);
        _output = null!;
    }

    private void Compress(ReadOnlySpan<byte> indices, int initBits)
    {
        _initBits = initBits;
        _clearFlag = false;
        _bitCount = initBits;
        _maxCode = MaxCodeFor(_bitCount);
        _clearCode = 1 << (initBits - 1);
        _endCode = _clearCode + 1;
        _freeEntry = _clearCode + 2;
        _accumulator = 0;
        _accumulatorBits = 0;
        _packetLength = 0;

        ResetHashTable();
        Output(_clearCode);

        if (indices.IsEmpty)
        {
            Output(_endCode);
            return;
        }

        int prefix = indices[0];
        for (int n = 1; n < indices.Length; n++)
        {
            int suffix = indices[n];
            int key = (suffix << MaxBits) + prefix;
            int slot = (suffix << HashShift) ^ prefix;

            if (_hashTable[slot] == key)
            {
                prefix = _codeTable[slot];
                continue;
            }

            if (_hashTable[slot] >= 0)
            {
                // Occupied by another string: secondary probe.
                int displacement = slot == 0 ? 1 : HashSize - slot;
                bool found = false;
                do
                {
                    slot -= displacement;
                    if (slot < 0)
                    {
                        slot += HashSize;
                    }

                    if (_hashTable[slot] == key)
                    {
                        prefix = _codeTable[slot];
                        found = true;
                        break;
                    }
                }
                while (_hashTable[slot] >= 0);

                if (found)
                {
                    continue;
                }
            }

            Output(prefix);
            prefix = suffix;
            if (_freeEntry < MaxMaxCode)
            {
                _codeTable[slot] = _freeEntry++;
                _hashTable[slot] = key;
            }
            else
            {
                ClearBlock();
            }
        }

        Output(prefix);
        Output(_endCode);
    }

    private void ClearBlock()
    {
        ResetHashTable();
        _freeEntry = _clearCode + 2;
        _clearFlag = true;
        Output(_clearCode);
    }

    private void ResetHashTable() => Array.Fill(_hashTable, -1);

    private static int MaxCodeFor(int bits) => (1 << bits) - 1;

    private void Output(int code)
    {
        _accumulator &= Masks[_accumulatorBits];
        _accumulator = _accumulatorBits > 0 ? _accumulator | (code << _accumulatorBits) : code;
        _accumulatorBits += _bitCount;

        while (_accumulatorBits >= 8)
        {
            AddByte((byte)(_accumulator & 0xFF));
            _accumulator >>= 8;
            _accumulatorBits -= 8;
        }

        // If the next entry won't fit in the current code size, widen the codes (or reset after a clear).
        if (_freeEntry > _maxCode || _clearFlag)
        {
            if (_clearFlag)
            {
                _bitCount = _initBits;
                _maxCode = MaxCodeFor(_bitCount);
                _clearFlag = false;
            }
            else
            {
                _bitCount++;
                _maxCode = _bitCount == MaxBits ? MaxMaxCode : MaxCodeFor(_bitCount);
            }
        }

        if (code == _endCode)
        {
            while (_accumulatorBits > 0)
            {
                AddByte((byte)(_accumulator & 0xFF));
                _accumulator >>= 8;
                _accumulatorBits -= 8;
            }

            FlushPacket();
        }
    }

    private void AddByte(byte value)
    {
        _packet[_packetLength++] = value;
        if (_packetLength >= 254)
        {
            FlushPacket();
        }
    }

    private void FlushPacket()
    {
        if (_packetLength == 0)
        {
            return;
        }

        _output.Write((byte)_packetLength);
        _output.Write(_packet.AsSpan(0, _packetLength));
        _packetLength = 0;
    }
}
