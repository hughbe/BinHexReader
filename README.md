# BinHexReader

A lightweight .NET library for reading BinHex 4.0 files (`.hqx`). BinHex writes a classic Macintosh file, with its data
fork, resource fork, type, creator and Finder flags, as lines of printable characters, so that it can travel through
email and Usenet, which carry only text. It was the usual way to send Mac files by email from the late 1980s.

## Features

- Decodes BinHex 4.0, with or without run-length compression
- Reads the file name (Mac OS Roman), type, creator, Finder flags and both forks
- Checks the CRCs of the header and of each fork, and reports a bad one rather than refusing the file
- Finds the data after mail headers or other text, with or without the "(This file must be converted with BinHex 4.0)"
  line, and with any line endings
- Tells BinHex from other data with `BinHexFile.IsBinHex`, without throwing
- Decodes eight characters at a time, and computes the CRCs with `System.IO.Hashing`, which uses carry-less
  multiplication where the processor has it
- Reads the name, type and creator as [MacTypes](https://github.com/hughbe/MacTypes) types, and depends on nothing else
  but MacTypes and `System.IO.Hashing`

## Installation

```sh
dotnet add package BinHexReader
```

## Usage

### Reading a BinHex file

```csharp
using BinHexReader;

using var stream = File.OpenRead("Expenses.hqx");
var file = new BinHexFile(stream);

BinHexHeader header = file.Header;
Console.WriteLine($"Name: {header.FileName}");
Console.WriteLine($"Type: {header.FileType}, creator: {header.Creator}");
Console.WriteLine($"Data fork: {header.DataForkLength} bytes");
Console.WriteLine($"Resource fork: {header.ResourceForkLength} bytes");

if (!file.IsCrcValid)
{
    Console.WriteLine("A CRC is not valid, so the file may be damaged.");
}
```

### Extracting the forks

The forks are decoded when the file is read and kept in memory.

```csharp
ReadOnlyMemory<byte> data = file.DataFork;
ReadOnlyMemory<byte> resources = file.ResourceFork;

File.WriteAllBytes("Expenses", data.Span);
```

### Reading BinHex from memory

```csharp
byte[] text = File.ReadAllBytes("message.eml");
if (BinHexFile.IsBinHex(text))
{
    var file = new BinHexFile(text);
}
```

## API overview

### BinHexFile

| Member | Description |
|--------|-------------|
| `BinHexFile(Stream)` | Reads the stream to its end and decodes it. The stream need not be seekable. |
| `BinHexFile(ReadOnlySpan<byte>)` | Decodes the text of a BinHex file. |
| `Header` | The header. |
| `DataFork`, `ResourceFork` | The forks. |
| `DataForkCrc`, `ResourceForkCrc` | The CRCs stored after each fork. |
| `IsDataForkCrcValid`, `IsResourceForkCrcValid` | Whether each fork matches its CRC. |
| `IsCrcValid` | Whether the header and both forks match their CRCs. |
| `IsBinHex(ReadOnlySpan<byte>)`, `IsBinHex(Stream)` | Whether the bytes, or the first 64 KB of the stream, hold BinHex 4.0. |

### BinHexHeader

The header is the first part of the decoded bytes. Its size depends on the length of the name.

| Size | Property | Description |
|-----:|----------|-------------|
| 1 + n | `FileName` | A `Str63`: a length byte, 1 to 63, then the name in Mac OS Roman. |
| 1 | `Version` | Always 0. |
| 4 | `FileType` | A `FourCharCode`, such as `TEXT`. |
| 4 | `Creator` | A `FourCharCode`, such as `ttxt`. |
| 2 | `FinderFlags` | |
| 4 | `DataForkLength` | |
| 4 | `ResourceForkLength` | |
| 2 | `Crc` | |

`IsCrcValid` says whether the CRC matches. The data fork and its CRC follow the header, and the resource fork and its
CRC follow the data fork.

### Other types

| Type | Description |
|------|-------------|
| `FinderFlags` | The Finder flags, with `GetColor()` for the label colour. |
| `Crc16` | CRC-16/XMODEM, computed with `System.IO.Hashing`. |

The file name and the four-character codes use the types of [MacTypes](https://github.com/hughbe/MacTypes), `Str63`
and `FourCharCode`, which are stored inline without allocating.

## Format

The encoded data starts with a colon and ends with a colon. Each character between them stands for six bits, from the
alphabet ``!"#$%&'()*+,-012345689@ABCDEFGHIJKLMNPQRSTUVXYZ[`abcdefhijklmpqr``, and line breaks are ignored. Writers
break lines every 64 characters.

The decoded bytes are run-length compressed: `0x90 n` repeats the byte before it until it has appeared `n` times, and
`0x90 0x00` stands for a single `0x90`. The runs cover the header, the forks and the CRCs alike.

Each CRC is CRC-16/XMODEM, computed as if two zero bytes followed the data it covers, so the CRC of the data and the
stored CRC together is 0.

## Building

```sh
dotnet build
dotnet test
```

## Dumper CLI

```sh
dotnet run --project dumper -- info Expenses.hqx
dotnet run --project dumper -- extract Expenses.hqx -o out
```

`info` shows the header and whether each CRC is valid, and exits with 2 if one is not. `extract` writes the data fork,
and the resource fork beside it with `.rsrc` added to its name.

## Benchmarks

```sh
dotnet run --project benchmarks -c Release
```

Results on an Apple M4 with .NET 10, measured while the machine was heavily loaded (load average around 30), so an idle
machine runs faster:

| Benchmark | Mean | Allocated |
|-----------|-----:|----------:|
| Decode Expenses (19.5 KB of text, with runs) | 24.7 µs | 15,488 B |
| Decode Expenses without runs (20.9 KB of text) | 14.6 µs | 15,488 B |
| Decode Runs (461 bytes of text) | 596 ns | 976 B |
| Detect BinHex | 7 ns | 0 B |

## Tests

The samples in `tests/Samples` were made with macOS's `binhex encode`, with run-length compression and without it
(`-R`, the `.norle.hqx` files), from five files whose type, creator, Finder flags and forks were set with `SetFile`.
`Expected` holds the forks they were made from. `Other/Runs.python.hqx` was written by Python's `binhex` module, which
ends lines with a carriage return alone.

## Requirements

- .NET 10.0 or later

## Releasing

Pushing a version tag such as `v1.0.1` runs `.github/workflows/release.yml`. It builds and tests the library, packs
it with the tag's version, and publishes the package and its symbols to NuGet with Trusted Publishing, so no API key
is stored. It needs a Trusted Publishing policy on nuget.org for this repository and `release.yml`, and the
repository secret `NUGET_USER` set to the nuget.org account name.

```bash
git tag v1.0.1
git push origin v1.0.1
```

## License

MIT License. See [LICENSE](LICENSE) for details.

Copyright (c) 2026 Hugh Bellamy

## About BinHex

BinHex 4.0, written by Yves Lempereur in 1985, replaced the hexadecimal of the earlier versions with six-bit
characters and added run-length compression and CRCs. It is the only version still in common use. RFC 1741 registers it
for MIME email as `application/mac-binhex40`.

## Related projects

- [MacBinaryReader](https://github.com/hughbe/MacBinaryReader): MacBinary I, II and III files
- [AppleSingleReader](https://github.com/hughbe/AppleSingleReader): AppleSingle and AppleDouble files
- [StuffItReader](https://github.com/hughbe/StuffItReader): StuffIt archives, which are often sent as BinHex
- [ResourceForkReader](https://github.com/hughbe/ResourceForkReader): Macintosh resource forks
- [HfsReader](https://github.com/hughbe/HfsReader): HFS volumes
