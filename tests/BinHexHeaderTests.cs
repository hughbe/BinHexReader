using System.Buffers.Binary;
using MacTypes;

namespace BinHexReader.Tests;

public class BinHexHeaderTests
{
    // A header with the given name, type and creator, both forks empty, and a valid CRC.
    private static byte[] CreateHeader(ReadOnlySpan<byte> name, ReadOnlySpan<byte> type, ReadOnlySpan<byte> creator)
    {
        byte[] data = new byte[1 + name.Length + BinHexHeader.FixedSize];
        data[0] = (byte)name.Length;
        name.CopyTo(data.AsSpan(1));
        int offset = 1 + name.Length + 1;
        type.CopyTo(data.AsSpan(offset));
        creator.CopyTo(data.AsSpan(offset + FourCharCode.Size));
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(data.Length - 2), Utilities.Crc16.Compute(data.AsSpan(0, data.Length - 2)));
        return data;
    }

    [Fact]
    public void Ctor_MacRomanNameAndCodes_DecodesThem()
    {
        // "Résumé" with é as Mac OS Roman 0x8E, and a creator with ƒ as Mac OS Roman 0xC4.
        var header = new BinHexHeader(CreateHeader([0x52, 0x8E, 0x73, 0x75, 0x6D, 0x8E], "TEXT"u8, [0xC4, .. "CEL"u8]));

        Assert.True(header.IsCrcValid);
        Assert.Equal("Résumé", header.FileName.ToString());
        Assert.Equal(6, header.FileName.Length);
        Assert.Equal(1 + 6 + BinHexHeader.FixedSize, header.Size);
        Assert.Equal(FourCharCode.FromString("TEXT"), header.FileType);
        Assert.Equal(FourCharCode.FromString("ƒCEL"), header.Creator);
        Assert.Equal("ƒCEL", header.Creator.ToString());
    }

    [Fact]
    public void Ctor_NulInName_IsPartOfTheName()
    {
        // The length byte counts the name, so a NUL inside it is kept rather than ending the name.
        var header = new BinHexHeader(CreateHeader([(byte)'A', 0, (byte)'B'], "TEXT"u8, "ttxt"u8));

        Assert.Equal(3, header.FileName.Length);
        Assert.Equal("A\0B", header.FileName.ToString());
        Assert.Equal(1 + 3 + BinHexHeader.FixedSize, header.Size);
    }

    [Fact]
    public void Ctor_63ByteName_ReadsAllOfIt()
    {
        byte[] name = new byte[Str63.Capacity];
        name.AsSpan().Fill((byte)'x');
        var header = new BinHexHeader(CreateHeader(name, "TEXT"u8, "ttxt"u8));

        Assert.Equal(new string('x', Str63.Capacity), header.FileName.ToString());
        Assert.True(header.IsCrcValid);
    }

    [Fact]
    public void Ctor_NameLongerThan63_Throws()
    {
        byte[] data = CreateHeader(new byte[Str63.Capacity + 1], "TEXT"u8, "ttxt"u8);

        Assert.Throws<ArgumentException>("data", () => new BinHexHeader(data));
    }

    [Fact]
    public void Ctor_TooShortForTheName_Throws()
    {
        byte[] data = CreateHeader("Expenses"u8, "TEXT"u8, "ttxt"u8);

        Assert.Throws<ArgumentException>("data", () => new BinHexHeader(data.AsSpan(0, data.Length - 1)));
    }
}
