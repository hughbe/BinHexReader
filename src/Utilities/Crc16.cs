using System.IO.Hashing;

namespace BinHexReader.Utilities;

/// <summary>
/// The CRC BinHex 4.0 uses for its header and forks: CRC-16/XMODEM (polynomial 0x1021, initial value 0, no reflection).
/// </summary>
public static class Crc16
{
    // A CRC computed most significant bit first can run in the top half of a wider register: with the polynomial
    // shifted up 16 bits, the low half stays 0 and the top half is the 16-bit CRC. This lets System.IO.Hashing's
    // CRC-32, which uses carry-less multiplication where the processor has it, compute CRC-16/XMODEM.
    private static readonly Crc32ParameterSet s_parameters = Crc32ParameterSet.Create(
        polynomial: 0x1021 << 16, initialValue: 0, finalXorValue: 0, reflectValues: false);

    /// <summary>
    /// Computes the CRC of the given bytes.
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The CRC.</returns>
    public static ushort Compute(ReadOnlySpan<byte> data) => (ushort)(Crc32.HashToUInt32(s_parameters, data) >> 16);
}
