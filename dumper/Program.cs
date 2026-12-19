using System.ComponentModel;
using BinHexReader;
using Spectre.Console;
using Spectre.Console.Cli;

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("binhex-dumper");
    config.AddCommand<InfoCommand>("info").WithDescription("Show a BinHex file's header and CRCs.");
    config.AddCommand<ExtractCommand>("extract").WithDescription("Write a BinHex file's forks to files.");
});

return app.Run(args);

sealed class InputSettings : CommandSettings
{
    [CommandArgument(0, "<input>")]
    [Description("The BinHex 4.0 file.")]
    public required string Input { get; init; }
}

sealed class ExtractSettings : CommandSettings
{
    [CommandArgument(0, "<input>")]
    [Description("The BinHex 4.0 file.")]
    public required string Input { get; init; }

    [CommandOption("-o|--output")]
    [Description("The folder to write to. Defaults to the current folder.")]
    public string? Output { get; init; }
}

static class Reader
{
    public static BinHexFile? Open(string path)
    {
        if (!File.Exists(path))
        {
            AnsiConsole.MarkupLineInterpolated($"[red]File not found[/]: {path}");
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return new BinHexFile(stream);
        }
        catch (ArgumentException ex)
        {
            AnsiConsole.MarkupLineInterpolated($"[red]Not a BinHex file[/]: {ex.Message}");
            return null;
        }
    }

    public static string Valid(bool valid) => valid ? "valid" : "not valid";
}

sealed class InfoCommand : Command<InputSettings>
{
    public override int Execute(CommandContext context, InputSettings settings, CancellationToken cancellationToken)
    {
        var file = Reader.Open(settings.Input);
        if (file is null)
        {
            return 1;
        }

        var header = file.Header;
        var table = new Table().AddColumn("Field").AddColumn("Value");
        void Row(string name, object value) => table.AddRow(Markup.Escape(name), Markup.Escape(value.ToString() ?? ""));
        Row("File name", header.FileName.ToString());
        Row("Version", header.Version);
        Row("File type", header.FileType.ToString());
        Row("Creator", header.Creator.ToString());
        Row("Finder flags", $"0x{(ushort)header.FinderFlags:X4} ({header.FinderFlags})");
        Row("Data fork", $"{header.DataForkLength} bytes");
        Row("Resource fork", $"{header.ResourceForkLength} bytes");
        Row("Header CRC", $"0x{header.Crc:X4} ({Reader.Valid(header.IsCrcValid)})");
        Row("Data fork CRC", $"0x{file.DataForkCrc:X4} ({Reader.Valid(file.IsDataForkCrcValid)})");
        Row("Resource fork CRC", $"0x{file.ResourceForkCrc:X4} ({Reader.Valid(file.IsResourceForkCrcValid)})");
        AnsiConsole.Write(table);
        return file.IsCrcValid ? 0 : 2;
    }
}

sealed class ExtractCommand : Command<ExtractSettings>
{
    public override int Execute(CommandContext context, ExtractSettings settings, CancellationToken cancellationToken)
    {
        var file = Reader.Open(settings.Input);
        if (file is null)
        {
            return 1;
        }

        if (!file.IsCrcValid)
        {
            AnsiConsole.MarkupLine("[yellow]Warning[/]: a CRC is not valid, so the file may be damaged.");
        }

        string folder = settings.Output ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(folder);
        string name = file.Header.FileName.Length > 0
            ? SafeName(file.Header.FileName.ToString())
            : Path.GetFileNameWithoutExtension(settings.Input);

        string dataPath = Path.Combine(folder, name);
        File.WriteAllBytes(dataPath, file.DataFork.Span);
        AnsiConsole.MarkupLineInterpolated($"Wrote the data fork to {dataPath} ({file.DataFork.Length} bytes).");
        if (file.ResourceFork.Length > 0)
        {
            string resourcePath = dataPath + ".rsrc";
            File.WriteAllBytes(resourcePath, file.ResourceFork.Span);
            AnsiConsole.MarkupLineInterpolated($"Wrote the resource fork to {resourcePath} ({file.ResourceFork.Length} bytes).");
        }

        return 0;
    }

    // Replaces characters no file system accepts, including ':' (the classic Mac OS separator) and '/'.
    private static string SafeName(string name)
    {
        var characters = name.ToCharArray();
        var invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < characters.Length; i++)
        {
            if (Array.IndexOf(invalid, characters[i]) >= 0 || characters[i] is ':' or '/' or '\\' or '<' or '>' or '"' or '|' or '?' or '*')
            {
                characters[i] = '_';
            }
        }

        return new string(characters);
    }
}
