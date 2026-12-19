using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BinHexReader.Utilities;

/// <summary>
/// The CRC BinHex 4.0 uses for its header and forks: CRC-16/XMODEM (polynomial 0x1021, initial value 0, no reflection).
/// </summary>
public static class Crc16
{
    private const ushort Polynomial = 0x1021;

    // The number of bytes folded into the CRC at a time.
    private const int Slice = 8;

    // Eight tables of 256 entries. Table k holds the CRC of a byte followed by k zero bytes, so eight bytes can be
    // folded into the CRC with eight independent lookups (slicing by eight).
    private static readonly ushort[] s_tables = CreateTables();

    /// <summary>
    /// Computes the CRC of the given bytes.
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <param name="crc">The CRC of the bytes before these, to continue from.</param>
    /// <returns>The CRC.</returns>
    public static ushort Compute(ReadOnlySpan<byte> data, ushort crc = 0)
    {
        ref ushort tables = ref MemoryMarshal.GetArrayDataReference(s_tables);
        ref byte source = ref MemoryMarshal.GetReference(data);
        int length = data.Length;
        int offset = 0;
        uint value = crc;
        for (; offset + Slice <= length; offset += Slice)
        {
            ulong word = BinaryPrimitives.ReadUInt64BigEndian(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref source, offset), Slice))
                ^ ((ulong)value << 48);
            value = (uint)(
                Unsafe.Add(ref tables, 7 * 256 + (int)(word >> 56)) ^
                Unsafe.Add(ref tables, 6 * 256 + (int)((word >> 48) & 0xFF)) ^
                Unsafe.Add(ref tables, 5 * 256 + (int)((word >> 40) & 0xFF)) ^
                Unsafe.Add(ref tables, 4 * 256 + (int)((word >> 32) & 0xFF)) ^
                Unsafe.Add(ref tables, 3 * 256 + (int)((word >> 24) & 0xFF)) ^
                Unsafe.Add(ref tables, 2 * 256 + (int)((word >> 16) & 0xFF)) ^
                Unsafe.Add(ref tables, 1 * 256 + (int)((word >> 8) & 0xFF)) ^
                Unsafe.Add(ref tables, (int)(word & 0xFF)));
        }

        for (; offset < length; offset++)
        {
            value = (ushort)((value << 8) ^ Unsafe.Add(ref tables, (int)(((value >> 8) ^ Unsafe.Add(ref source, offset)) & 0xFF)));
        }

        return (ushort)value;
    }

    private static ushort[] CreateTables()
    {
        var tables = new ushort[Slice * 256];
        for (int i = 0; i < 256; i++)
        {
            int crc = i << 8;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? (crc << 1) ^ Polynomial : crc << 1;
            }

            tables[i] = (ushort)crc;
        }

        for (int k = 1; k < Slice; k++)
        {
            for (int i = 0; i < 256; i++)
            {
                ushort previous = tables[(k - 1) * 256 + i];
                tables[k * 256 + i] = (ushort)((previous << 8) ^ tables[previous >> 8]);
            }
        }

        return tables;
    }
}
