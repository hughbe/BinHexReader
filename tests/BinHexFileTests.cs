using System.Text;

namespace BinHexReader.Tests;

public class BinHexFileTests
{
    // The files the samples were made from with macOS's `binhex encode`, with and without run-length compression
    // (-R): name, type, creator and Finder flags. The forks are in Samples/Expected.
    public static TheoryData<string, string, string, string, FinderFlags> Sources() => new()
    {
        { "Expenses", "Expenses", "XLBN", "XCEL", FinderFlags.None },
        { "Résumé ƒ", "Résumé ƒ", "TEXT", "ttxt", FinderFlags.HasBundle },
        { "Resource Only", "Resource Only", "rsrc", "RSED", FinderFlags.IsInvisible },
        { "Runs", "Runs", "BINA", "????", FinderFlags.None },
        { "Empty", "Empty", "TEXT", "MPS ", FinderFlags.None },
    };

    private static byte[] Expected(string source, string fork) => File.ReadAllBytes(Path.Combine("Samples", "Expected", $"{source}.{fork}"));

    [Theory]
    [MemberData(nameof(Sources))]
    public void Ctor_Samples_ReadTheFileAsEncoded(string source, string name, string type, string creator, FinderFlags flags)
    {
        foreach (string suffix in new[] { ".hqx", ".norle.hqx" })
        {
            using var stream = File.OpenRead(Path.Combine("Samples", source + suffix));
            var file = new BinHexFile(stream);
            var header = file.Header;

            Assert.Equal(name, header.FileName.ToString());
            Assert.True(header.FileName.Equals(name));
            Assert.Equal(type, header.FileType.ToString());
            Assert.Equal(creator, (string)header.Creator);
            Assert.Equal(0, header.Version);
            Assert.Equal(Encoding.Latin1.GetByteCount(name), header.FileName.Length);
            Assert.Equal(1 + header.FileName.Length + BinHexHeader.FixedSize, header.Size);
            Assert.Equal(expected: Expected(source, "data").Length, actual: (int)header.DataForkLength);
            Assert.Equal(Expected(source, "data"), file.DataFork.ToArray());
            Assert.Equal(Expected(source, "rsrc"), file.ResourceFork.ToArray());
            Assert.True(header.IsCrcValid);
            Assert.True(file.IsDataForkCrcValid);
            Assert.True(file.IsResourceForkCrcValid);
            Assert.True(file.IsCrcValid);
            Assert.Equal(flags, header.FinderFlags);
        }
    }

    [Fact]
    public void Ctor_PythonEncoder_ReadsItsCarriageReturns()
    {
        // Written by Python's binhex module, which ends lines with CR alone.
        using var stream = File.OpenRead(Path.Combine("Samples", "Other", "Runs.python.hqx"));
        var file = new BinHexFile(stream);
        Assert.Equal("Runs", file.Header.FileName.ToString());
        Assert.Equal("????", file.Header.FileType.ToString());
        Assert.Equal(Expected("Runs", "data"), file.DataFork.ToArray());
        Assert.True(file.IsCrcValid);
    }

    [Fact]
    public void Ctor_MailWithCrLfAndTrailingText_ReadsIt()
    {
        string sample = File.ReadAllText(Path.Combine("Samples", "Runs.hqx"), Encoding.Latin1);
        string mail = "From: someone\r\nSubject: Runs\r\n\r\n" + sample.ReplaceLineEndings("\r\n") + "\r\n-- \r\nSignature: with a colon\r\n";
        var file = new BinHexFile(Encoding.Latin1.GetBytes(mail));
        Assert.Equal(Expected("Runs", "data"), file.DataFork.ToArray());
        Assert.True(file.IsCrcValid);
    }

    [Fact]
    public void Ctor_NoMarkerLine_FindsTheColonAtALineStart()
    {
        string sample = File.ReadAllText(Path.Combine("Samples", "Résumé ƒ.hqx"), Encoding.Latin1);
        string withoutMarker = "Notes: not data\n" + sample[sample.IndexOf(':')..];
        byte[] bytes = Encoding.Latin1.GetBytes(withoutMarker);
        Assert.True(BinHexFile.IsBinHex(bytes));
        var file = new BinHexFile(bytes);
        Assert.Equal(Expected("Résumé ƒ", "rsrc"), file.ResourceFork.ToArray());
    }

    [Fact]
    public void Ctor_NonSeekableStream_ReadsIt()
    {
        using var stream = new UnseekableStream(File.ReadAllBytes(Path.Combine("Samples", "Expenses.hqx")));
        var file = new BinHexFile(stream);
        Assert.Equal(Expected("Expenses", "data"), file.DataFork.ToArray());
    }

    [Fact]
    public void Ctor_ChangedForkByte_ReportsTheBadCrc()
    {
        // Change one character inside the data, after the header, so the data fork's CRC no longer matches.
        byte[] bytes = File.ReadAllBytes(Path.Combine("Samples", "Expenses.norle.hqx"));
        int position = Array.IndexOf(bytes, (byte)':') + 200;
        bytes[position] = bytes[position] == (byte)'A' ? (byte)'B' : (byte)'A';
        var file = new BinHexFile(bytes);
        Assert.True(file.Header.IsCrcValid);
        Assert.False(file.IsDataForkCrcValid);
        Assert.True(file.IsResourceForkCrcValid);
        Assert.False(file.IsCrcValid);
    }

    public static TheoryData<string> Recognised() => new() { "Expenses.hqx", "Empty.norle.hqx", "Other/Runs.python.hqx" };

    [Theory]
    [MemberData(nameof(Recognised))]
    public void IsBinHex_Samples_IsTrue(string sample)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine("Samples", sample));
        Assert.True(BinHexFile.IsBinHex(bytes));
        using var stream = new MemoryStream(bytes);
        Assert.True(BinHexFile.IsBinHex(stream));
        Assert.Equal(0, stream.Position);
    }

    [Theory]
    [InlineData("Expected/Expenses.data")]
    [InlineData("Expected/Résumé ƒ.rsrc")]
    public void IsBinHex_OtherData_IsFalse(string sample)
    {
        Assert.False(BinHexFile.IsBinHex(File.ReadAllBytes(Path.Combine("Samples", sample))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no data here")]
    [InlineData("time: 12:30")]
    public void Ctor_NoData_Throws(string text)
    {
        Assert.False(BinHexFile.IsBinHex(Encoding.ASCII.GetBytes(text)));
        Assert.Throws<ArgumentException>("text", () => new BinHexFile(Encoding.ASCII.GetBytes(text)));
    }

    [Fact]
    public void Ctor_InvalidCharacter_Throws()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine("Samples", "Runs.hqx"));
        bytes[Array.IndexOf(bytes, (byte)':') + 10] = (byte)'7';
        Assert.Throws<ArgumentException>("text", () => new BinHexFile(bytes));
    }

    [Fact]
    public void Ctor_Truncated_Throws()
    {
        string sample = File.ReadAllText(Path.Combine("Samples", "Expenses.hqx"), Encoding.Latin1);
        string cut = sample[..(sample.Length / 2)] + ":";
        Assert.Throws<ArgumentException>("text", () => new BinHexFile(Encoding.Latin1.GetBytes(cut)));
        string unclosed = sample[..sample.LastIndexOf(':')];
        Assert.Throws<ArgumentException>("text", () => new BinHexFile(Encoding.Latin1.GetBytes(unclosed)));
    }

    [Fact]
    public void Ctor_NullStream_Throws()
    {
        Assert.Throws<ArgumentNullException>("stream", () => new BinHexFile((Stream)null!));
    }

    [Fact]
    public void Ctor_DamagedFiles_ReadOrThrowArgumentException()
    {
        // Stable seed, so a failure reproduces.
        var random = new Random(19850101);
        string[] samples = Directory.GetFiles("Samples", "*.hqx");
        for (int i = 0; i < 5_000; i++)
        {
            byte[] bytes = File.ReadAllBytes(samples[random.Next(samples.Length)]);
            int start = Array.IndexOf(bytes, (byte)':');
            int changes = random.Next(1, 6);
            for (int c = 0; c < changes; c++)
            {
                int position = start + random.Next(Math.Min(bytes.Length - start, 120));
                bytes[position] = random.Next(4) == 0 ? (byte)random.Next(256) : (byte)"!\"#$%&'()*+,-012345689@ABCDEFGHIJKLMNPQRSTUVXYZ[`abcdefhijklmpqr"[random.Next(64)];
            }

            if (random.Next(4) == 0)
            {
                bytes = bytes[..random.Next(bytes.Length)];
            }

            try
            {
                var file = new BinHexFile(bytes);
                _ = file.Header.FileName.ToString();
                _ = file.DataFork.Length + file.ResourceFork.Length;
            }
            catch (ArgumentException)
            {
            }
        }
    }

    private sealed class UnseekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
