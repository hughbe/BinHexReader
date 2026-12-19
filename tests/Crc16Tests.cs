namespace BinHexReader.Tests;

public class Crc16Tests
{
    // CRC-16/XMODEM one bit at a time, to check the table-driven version against.
    private static ushort Reference(ReadOnlySpan<byte> data)
    {
        int crc = 0;
        foreach (byte b in data)
        {
            crc ^= b << 8;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
            }
        }

        return (ushort)crc;
    }

    [Fact]
    public void Compute_CheckValue()
    {
        // The catalogued check value of CRC-16/XMODEM over "123456789".
        Assert.Equal(0x31C3, Utilities.Crc16.Compute("123456789"u8));
    }

    [Fact]
    public void Compute_MatchesBitwiseReference()
    {
        var random = new Random(1987);
        for (int length = 0; length < 300; length++)
        {
            byte[] data = new byte[length];
            random.NextBytes(data);
            Assert.Equal(Reference(data), Utilities.Crc16.Compute(data));

            int split = length / 3;
            Assert.Equal(Reference(data), Utilities.Crc16.Compute(data.AsSpan(split), Utilities.Crc16.Compute(data.AsSpan(0, split))));
        }
    }
}
