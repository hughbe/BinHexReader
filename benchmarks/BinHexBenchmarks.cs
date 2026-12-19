using BenchmarkDotNet.Attributes;

namespace BinHexReader.Benchmarks;

[MemoryDiagnoser]
public class BinHexBenchmarks
{
    private byte[] _compressed = null!;
    private byte[] _uncompressed = null!;
    private byte[] _runs = null!;

    [GlobalSetup]
    public void Setup()
    {
        string samples = Path.Combine(AppContext.BaseDirectory, "Samples");

        // An Excel worksheet with a 15,333-byte data fork, with and without run-length compression.
        _compressed = File.ReadAllBytes(Path.Combine(samples, "Expenses.hqx"));
        _uncompressed = File.ReadAllBytes(Path.Combine(samples, "Expenses.norle.hqx"));

        // 827 bytes, most of them in runs.
        _runs = File.ReadAllBytes(Path.Combine(samples, "Runs.hqx"));
    }

    [Benchmark(Description = "Decode Expenses (19.5 KB of text)")]
    public BinHexFile DecodeCompressed() => new(_compressed);

    [Benchmark(Description = "Decode Expenses without runs (20.9 KB)")]
    public BinHexFile DecodeUncompressed() => new(_uncompressed);

    [Benchmark(Description = "Decode Runs (461 bytes of text)")]
    public BinHexFile DecodeRuns() => new(_runs);

    [Benchmark(Description = "Detect BinHex")]
    public bool Detect() => BinHexFile.IsBinHex(_compressed);
}
