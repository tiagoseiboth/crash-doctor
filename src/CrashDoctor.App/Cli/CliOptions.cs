using System.IO;

namespace CrashDoctor.App.Cli;

public enum CliCommand
{
    Help,
    Scan,
    ImportHWiNFO,
    Recorder
}

public sealed record CliOptions(
    bool IsValid,
    CliCommand Command,
    IReadOnlyList<string> ExportFormats,
    string OutputDirectory,
    int DaysBack,
    bool AllowOnlineSymbols,
    string? InputFile,
    string? RecorderAction,
    bool Minimized,
    string? ErrorMessage)
{
    public static CliOptions Parse(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
        {
            return new CliOptions(true, CliCommand.Help, ["json"], ".", 14, false, null, null, false, null);
        }

        var cmdToken = args[0].ToLowerInvariant();
        switch (cmdToken)
        {
            case "scan":
                return ParseScan(args[1..]);

            case "import-hwinfo":
                if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
                    return Invalid("Uso: import-hwinfo <caminho.csv>");
                return new CliOptions(true, CliCommand.ImportHWiNFO, [], ".", 14, false, args[1], null, false, null);

            case "recorder":
                if (args.Length < 2)
                    return Invalid("Uso: recorder start|stop|status|register|unregister");
                var action = args[1].ToLowerInvariant();
                if (action is not ("start" or "stop" or "status" or "register" or "unregister"))
                    return Invalid($"Acao desconhecida para recorder: {args[1]}");
                var min = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
                return new CliOptions(true, CliCommand.Recorder, [], ".", 14, false, null, action, min, null);

            default:
                return Invalid($"Comando desconhecido: {args[0]}");
        }
    }

    private static CliOptions ParseScan(string[] rest)
    {
        IReadOnlyList<string> formats = ["json"];
        string outDir = Path.Combine(Environment.CurrentDirectory, "crashdoctor-out");
        int days = 14;
        bool pdb = false;

        for (int i = 0; i < rest.Length; i++)
        {
            var arg = rest[i];
            if (arg.Equals("--export", StringComparison.OrdinalIgnoreCase) && i + 1 < rest.Length)
            {
                formats = rest[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
            else if (arg.Equals("--out", StringComparison.OrdinalIgnoreCase) && i + 1 < rest.Length)
            {
                outDir = rest[++i];
            }
            else if (arg.Equals("--days", StringComparison.OrdinalIgnoreCase) && i + 1 < rest.Length && int.TryParse(rest[++i], out var d))
            {
                days = Math.Max(1, d);
            }
            else if (arg.Equals("--pdb-online", StringComparison.OrdinalIgnoreCase))
            {
                pdb = true;
            }
            else
            {
                return Invalid($"Parametro invalido em scan: {arg}");
            }
        }

        return new CliOptions(true, CliCommand.Scan, formats, outDir, days, pdb, null, null, false, null);
    }

    private static CliOptions Invalid(string message)
        => new(false, CliCommand.Help, [], ".", 14, false, null, null, false, message);
}
