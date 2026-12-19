using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BinHexReader.Utilities;
using MacTypes;

namespace BinHexReader;

/// <summary>
/// A BinHex 4.0 file: a Macintosh file's name, type, creator, Finder flags and forks, run-length compressed and written
/// as lines of printable characters. The file is decoded when it is read, and the forks are kept in memory.
/// </summary>
public sealed class BinHexFile
{
    /// <summary>
    /// The text of the line that comes before the encoded data in a file BinHex wrote.
    /// </summary>
    public const string Marker = "(This file must be converted with BinHex";

    // The character that starts and ends the encoded data.
    private const byte Delimiter = (byte)':';

    // In the decoded bytes, 0x90 marks a run: 0x90 n repeats the byte before it until it has appeared n times, and
    // 0x90 0 stands for 0x90 itself.
    private const byte RunMarker = 0x90;

    // The size of a CRC after the header and each fork.
    private const int CrcSize = 2;

    // How far into a stream IsBinHex looks for the marker or the start of the data.
    private const int DetectionLength = 64 * 1024;

    private static ReadOnlySpan<byte> MarkerBytes => "(This file must be converted with BinHex"u8;

    private readonly byte[] _forks;

    /// <summary>
    /// Gets the header.
    /// </summary>
    public BinHexHeader Header { get; }

    /// <summary>
    /// Gets the data fork.
    /// </summary>
    public ReadOnlyMemory<byte> DataFork => _forks.AsMemory(0, (int)Header.DataForkLength);

    /// <summary>
    /// Gets the resource fork.
    /// </summary>
    public ReadOnlyMemory<byte> ResourceFork => _forks.AsMemory((int)Header.DataForkLength + CrcSize, (int)Header.ResourceForkLength);

    /// <summary>
    /// Gets the CRC stored after the data fork.
    /// </summary>
    public ushort DataForkCrc { get; }

    /// <summary>
    /// Gets the CRC stored after the resource fork.
    /// </summary>
    public ushort ResourceForkCrc { get; }

    /// <summary>
    /// Gets whether <see cref="DataForkCrc"/> matches the data fork.
    /// </summary>
    public bool IsDataForkCrcValid { get; }

    /// <summary>
    /// Gets whether <see cref="ResourceForkCrc"/> matches the resource fork.
    /// </summary>
    public bool IsResourceForkCrcValid { get; }

    /// <summary>
    /// Gets whether the header's CRC and both forks' CRCs are valid.
    /// </summary>
    public bool IsCrcValid => Header.IsCrcValid && IsDataForkCrcValid && IsResourceForkCrcValid;

    /// <summary>
    /// Initializes a new instance of the <see cref="BinHexFile"/> class by reading a stream to its end.
    /// </summary>
    /// <param name="stream">The stream, from its current position.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the stream cannot be read or does not hold BinHex 4.0 data.</exception>
    public BinHexFile(Stream stream)
        : this(ReadToEnd(stream))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BinHexFile"/> class from the text of a BinHex 4.0 file.
    /// </summary>
    /// <param name="text">The file's bytes. Text before the marker or the opening colon, and after the closing colon, is ignored.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="text"/> does not hold BinHex 4.0 data.</exception>
    public BinHexFile(ReadOnlySpan<byte> text)
    {
        int start = FindStart(text);
        if (start < 0)
        {
            throw new ArgumentException("Invalid BinHex file: it has no data starting with a colon.", nameof(text));
        }

        ReadOnlySpan<byte> encoded = text[(start + 1)..];
        byte[] decoded = ArrayPool<byte>.Shared.Rent(DecodedLength(encoded.Length));
        try
        {
            int length = Decode(encoded, decoded);
            var runs = new RunLengthReader(decoded.AsSpan(0, length));

            Span<byte> header = stackalloc byte[1 + Str63.Capacity + BinHexHeader.FixedSize];
            if (runs.Read(header[..1]) < 1 || header[0] > Str63.Capacity)
            {
                throw new ArgumentException("Invalid BinHex file: the header is not valid.", nameof(text));
            }

            int headerSize = 1 + header[0] + BinHexHeader.FixedSize;
            if (runs.Read(header[1..headerSize]) < headerSize - 1)
            {
                throw new ArgumentException("Invalid BinHex file: the data ends inside the header.", nameof(text));
            }

            Header = new BinHexHeader(header[..headerSize]);
            long forksLength = (long)Header.DataForkLength + CrcSize + Header.ResourceForkLength + CrcSize;
            if (forksLength > Array.MaxLength || forksLength > (long)length * byte.MaxValue)
            {
                throw new ArgumentException("Invalid BinHex file: the forks are longer than the data can hold.", nameof(text));
            }

            _forks = GC.AllocateUninitializedArray<byte>((int)forksLength);
            if (runs.Read(_forks) < _forks.Length)
            {
                throw new ArgumentException("Invalid BinHex file: the data ends before the resource fork does.", nameof(text));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(decoded);
        }

        int dataEnd = (int)Header.DataForkLength + CrcSize;
        DataForkCrc = (ushort)(_forks[dataEnd - 2] << 8 | _forks[dataEnd - 1]);
        ResourceForkCrc = (ushort)(_forks[^2] << 8 | _forks[^1]);
        IsDataForkCrcValid = Crc16.Compute(_forks.AsSpan(0, dataEnd)) == 0;
        IsResourceForkCrcValid = Crc16.Compute(_forks.AsSpan(dataEnd)) == 0;
    }

    /// <summary>
    /// Determines whether bytes hold the start of a BinHex 4.0 file: the marker line, or a line that starts with a
    /// colon and goes on with BinHex characters.
    /// </summary>
    /// <param name="text">The first bytes of a file.</param>
    /// <returns><see langword="true"/> if the bytes look like BinHex 4.0.</returns>
    public static bool IsBinHex(ReadOnlySpan<byte> text) => FindStart(text) >= 0;

    /// <summary>
    /// Determines whether a stream holds a BinHex 4.0 file, as <see cref="IsBinHex(ReadOnlySpan{byte})"/> decides from
    /// its first 64 KB. A seekable stream's position is left where it was.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <returns><see langword="true"/> if the stream looks like BinHex 4.0.</returns>
    public static bool IsBinHex(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        long start = stream.CanSeek ? stream.Position : 0;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(DetectionLength);
        try
        {
            int read = stream.ReadAtLeast(buffer.AsSpan(0, DetectionLength), DetectionLength, throwOnEndOfStream: false);
            return IsBinHex(buffer.AsSpan(0, read));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            if (stream.CanSeek)
            {
                stream.Position = start;
            }
        }
    }

    private static byte[] ReadToEnd(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        }

        if (stream.CanSeek)
        {
            long remaining = stream.Length - stream.Position;
            if (remaining > Array.MaxLength)
            {
                throw new ArgumentException("Invalid BinHex file: the stream is too long.", nameof(stream));
            }

            var bytes = GC.AllocateUninitializedArray<byte>((int)remaining);
            stream.ReadExactly(bytes);
            return bytes;
        }

        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // Finds the colon that starts the data: the first one after the marker, or without a marker the first at the
    // start of a line that BinHex characters follow. Returns -1 if there is none.
    private static int FindStart(ReadOnlySpan<byte> text)
    {
        int marker = text.IndexOf(MarkerBytes);
        if (marker >= 0)
        {
            int colon = text[marker..].IndexOf(Delimiter);
            return colon < 0 ? -1 : marker + colon;
        }

        int position = 0;
        while (true)
        {
            int colon = text[position..].IndexOf(Delimiter);
            if (colon < 0)
            {
                return -1;
            }

            colon += position;
            bool atLineStart = colon == 0 || text[colon - 1] is (byte)'\r' or (byte)'\n';
            if (atLineStart && colon + 1 < text.Length && DecodeTable[text[colon + 1]] < 64)
            {
                return colon;
            }

            position = colon + 1;
        }
    }

    // Decodes the six-bit characters up to the closing colon into bytes, skipping line breaks and spaces. Returns the
    // number of bytes written. The destination needs DecodeSlack bytes beyond the decoded length.
    private static int Decode(ReadOnlySpan<byte> encoded, Span<byte> destination)
    {
        if (destination.Length < DecodedLength(encoded.Length))
        {
            throw new ArgumentException("Destination is too short.", nameof(destination));
        }

        ref byte source = ref MemoryMarshal.GetReference(encoded);
        ref byte output = ref MemoryMarshal.GetReference(destination);
        ref byte table = ref MemoryMarshal.GetReference(DecodeTable);
        ulong bits = 0;
        int bitCount = 0;
        int written = 0;
        int i = 0;
        int length = encoded.Length;
        while (i < length)
        {
            // Eight characters (six bytes) at a time while none of them is a line break, a space or the closing colon.
            // The eight bytes written include two that the next step overwrites.
            while (i + 8 <= length)
            {
                ref byte group = ref Unsafe.Add(ref source, i);
                ulong a = Unsafe.Add(ref table, group);
                ulong b = Unsafe.Add(ref table, Unsafe.Add(ref group, 1));
                ulong c = Unsafe.Add(ref table, Unsafe.Add(ref group, 2));
                ulong d = Unsafe.Add(ref table, Unsafe.Add(ref group, 3));
                ulong e = Unsafe.Add(ref table, Unsafe.Add(ref group, 4));
                ulong f = Unsafe.Add(ref table, Unsafe.Add(ref group, 5));
                ulong g = Unsafe.Add(ref table, Unsafe.Add(ref group, 6));
                ulong h = Unsafe.Add(ref table, Unsafe.Add(ref group, 7));
                if (((a | b | c | d | e | f | g | h) & 0xC0) != 0)
                {
                    break;
                }

                bits = (bits << 48) | (a << 42) | (b << 36) | (c << 30) | (d << 24) | (e << 18) | (f << 12) | (g << 6) | h;
                ulong value = (bits >> bitCount) << 16;
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref output, written), BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(value) : value);
                written += 6;
                bits &= (1UL << bitCount) - 1;
                i += 8;
            }

            if (i >= length)
            {
                break;
            }

            byte character = Unsafe.Add(ref source, i++);
            byte decoded = Unsafe.Add(ref table, character);
            if (decoded < 64)
            {
                bits = (bits << 6) | decoded;
                bitCount += 6;
                if (bitCount >= 8)
                {
                    bitCount -= 8;
                    Unsafe.Add(ref output, written++) = (byte)(bits >> bitCount);
                    bits &= (1UL << bitCount) - 1;
                }
            }
            else if (decoded == Space)
            {
                continue;
            }
            else if (character == Delimiter)
            {
                return written;
            }
            else
            {
                throw new ArgumentException($"Invalid BinHex file: 0x{character:X2} is not a BinHex character.", "text");
            }
        }

        throw new ArgumentException("Invalid BinHex file: the data has no closing colon.", "text");
    }

    // The most bytes Decode writes for a number of characters: three for every four, and the slack of the eight-byte
    // writes.
    private static int DecodedLength(int characters) => characters / 4 * 3 + 3 + DecodeSlack;

    private const int DecodeSlack = 8;

    // The value of each BinHex character, Space for a line break, tab or space, and Invalid for anything else.
    private const byte Space = 0x80;
    private const byte Invalid = 0xFF;

    private static ReadOnlySpan<byte> DecodeTable =>
    [
        // 0x00
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x80, 0x80, 0xFF, 0xFF, 0x80, 0xFF, 0xFF,
        // 0x10
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        // 0x20: space ! " # $ % & ' ( ) * + , - . /
        0x80, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0xFF, 0xFF,
        // 0x30: 0 1 2 3 4 5 6 7 8 9 : ; < = > ?
        0x0D, 0x0E, 0x0F, 0x10, 0x11, 0x12, 0x13, 0xFF, 0x14, 0x15, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        // 0x40: @ A B C D E F G H I J K L M N O
        0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0xFF,
        // 0x50: P Q R S T U V W X Y Z [ \ ] ^ _
        0x25, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x2B, 0xFF, 0x2C, 0x2D, 0x2E, 0x2F, 0xFF, 0xFF, 0xFF, 0xFF,
        // 0x60: ` a b c d e f g h i j k l m n o
        0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0xFF, 0x37, 0x38, 0x39, 0x3A, 0x3B, 0x3C, 0xFF, 0xFF,
        // 0x70: p q r s t u v w x y z { | } ~ DEL
        0x3D, 0x3E, 0x3F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        // 0x80 to 0xFF
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
    ];

    // Reads the decoded bytes with their runs expanded, as many as a destination asks for at a time.
    private ref struct RunLengthReader(ReadOnlySpan<byte> source)
    {
        private readonly ReadOnlySpan<byte> _source = source;
        private int _position;
        private int _repeat;
        private byte _last;
        private bool _hasLast;

        // How many bytes to look at one at a time for the next run marker before searching for it.
        private const int NearbyMarker = 16;

        // Fills the destination as far as the data goes, and returns the number of bytes written.
        public int Read(scoped Span<byte> destination)
        {
            ref byte source = ref MemoryMarshal.GetReference(_source);
            int sourceLength = _source.Length;
            int position = _position;
            int written = 0;
            while (written < destination.Length)
            {
                if (_repeat > 0)
                {
                    int count = Math.Min(_repeat, destination.Length - written);
                    destination.Slice(written, count).Fill(_last);
                    written += count;
                    _repeat -= count;
                    continue;
                }

                // Copy bytes up to the next run marker. Runs in BinHex are often a few bytes apart, so look at the
                // next few bytes one at a time before searching the rest.
                int limit = Math.Min(destination.Length - written, sourceLength - position);
                ReadOnlySpan<byte> window = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref source, position), limit);
                int probe = Math.Min(NearbyMarker, limit);
                int literal = 0;
                while (literal < probe && Unsafe.Add(ref source, position + literal) != RunMarker)
                {
                    literal++;
                }

                if (literal == probe && probe < limit)
                {
                    int found = window[probe..].IndexOf(RunMarker);
                    literal = found < 0 ? limit : probe + found;
                }

                if (literal > 0)
                {
                    window[..literal].CopyTo(destination[written..]);
                    written += literal;
                    position += literal;
                    _last = Unsafe.Add(ref source, position - 1);
                    _hasLast = true;
                }

                if (written == destination.Length || position == sourceLength)
                {
                    break;
                }

                if (position + 1 >= sourceLength)
                {
                    throw new ArgumentException("Invalid BinHex file: the data ends inside a run.", "text");
                }

                byte runLength = Unsafe.Add(ref source, position + 1);
                position += 2;
                if (runLength == 0)
                {
                    destination[written++] = RunMarker;
                    _last = RunMarker;
                    _hasLast = true;
                }
                else if (!_hasLast)
                {
                    throw new ArgumentException("Invalid BinHex file: the data starts with a run.", "text");
                }
                else
                {
                    _repeat = runLength - 1;
                }
            }

            _position = position;
            return written;
        }
    }
}
