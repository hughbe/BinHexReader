using System.Buffers.Binary;
using BinHexReader.Utilities;
using MacTypes;

namespace BinHexReader;

/// <summary>
/// The header at the start of a BinHex 4.0 file's decoded bytes: the file name, type, creator, Finder flags and the
/// lengths of the two forks, followed by a CRC.
/// </summary>
public readonly struct BinHexHeader
{
    /// <summary>
    /// The size of the header after the name: version (1), type (4), creator (4), flags (2), the two fork lengths
    /// (4 each) and the CRC (2).
    /// </summary>
    public const int FixedSize = 21;

    /// <summary>
    /// The smallest header: a one-byte name length with an empty name, and the fixed part.
    /// </summary>
    public const int MinimumSize = 1 + FixedSize;

    /// <summary>
    /// Gets the file name: up to 63 bytes of Mac OS Roman text, with the length byte that starts the header.
    /// </summary>
    public Str63 FileName { get; }

    /// <summary>
    /// Gets the version byte after the name, always 0.
    /// </summary>
    public byte Version { get; }

    /// <summary>
    /// Gets the file type, such as <c>TEXT</c>.
    /// </summary>
    public FourCharCode FileType { get; }

    /// <summary>
    /// Gets the file's creator, such as <c>ttxt</c>.
    /// </summary>
    public FourCharCode Creator { get; }

    /// <summary>
    /// Gets the Finder flags.
    /// </summary>
    public FinderFlags FinderFlags { get; }

    /// <summary>
    /// Gets the length of the data fork in bytes.
    /// </summary>
    public uint DataForkLength { get; }

    /// <summary>
    /// Gets the length of the resource fork in bytes.
    /// </summary>
    public uint ResourceForkLength { get; }

    /// <summary>
    /// Gets the CRC stored after the header.
    /// </summary>
    public ushort Crc { get; }

    /// <summary>
    /// Gets whether <see cref="Crc"/> matches the header's bytes.
    /// </summary>
    public bool IsCrcValid { get; }

    /// <summary>
    /// Gets the size of the header in bytes, with its name and CRC.
    /// </summary>
    public int Size => 1 + FileName.Length + FixedSize;

    /// <summary>
    /// Initializes a new instance of the <see cref="BinHexHeader"/> struct from decoded bytes that start with a header.
    /// </summary>
    /// <param name="data">The decoded bytes; only the header is read.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="data"/> is shorter than the header or the name is longer than 63 bytes.</exception>
    public BinHexHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length < MinimumSize)
        {
            throw new ArgumentException("Invalid BinHex header: it is too short.", nameof(data));
        }

        int nameLength = data[0];
        if (nameLength > Str63.Capacity)
        {
            throw new ArgumentException($"Invalid BinHex header: the file name is longer than {Str63.Capacity} bytes.", nameof(data));
        }

        if (data.Length < 1 + nameLength + FixedSize)
        {
            throw new ArgumentException("Invalid BinHex header: it is too short.", nameof(data));
        }

        // The length byte and the text only, so the bytes after the name in the string are 0.
        int offset = 1 + nameLength;
        FileName = new Str63(data[..offset]);
        Version = data[offset];
        offset += 1;
        FileType = new FourCharCode(data[offset..]);
        offset += FourCharCode.Size;
        Creator = new FourCharCode(data[offset..]);
        offset += FourCharCode.Size;
        FinderFlags = (FinderFlags)BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
        offset += 2;
        DataForkLength = BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);
        offset += 4;
        ResourceForkLength = BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);
        offset += 4;
        Crc = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
        offset += 2;

        // BinHex computes the CRC as if two zero bytes followed the data, so the CRC over the data and the stored
        // CRC together is 0.
        IsCrcValid = Crc16.Compute(data[..offset]) == 0;
    }
}
