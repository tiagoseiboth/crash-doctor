using System.Diagnostics;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Dumps;

public sealed class MinidumpCollector(
    int daysBack = 30,
    bool allowOnlineSymbols = false,
    string? symbolCacheDir = null) : ICollector<IReadOnlyList<CrashEvent>>
{
    public string Name => "Minidumps & LiveKernelReports";

    public Task<CollectorResult<IReadOnlyList<CrashEvent>>> CollectAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        return Task.Run(() => CollectSync(sw, cancellationToken), cancellationToken);
    }

    private CollectorResult<IReadOnlyList<CrashEvent>> CollectSync(Stopwatch sw, CancellationToken ct)
    {
        var events = new List<CrashEvent>();
        var notes = new List<string>();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, daysBack));
        var symbolResolver = new OptInSymbolResolver(symbolCacheDir ?? Path.Combine(AppContext.BaseDirectory, "symbols"));

        ScanFolder(@"C:\Windows\Minidump", "*.dmp", CrashEventSource.Minidump, cutoff, events, notes, symbolResolver, ct);
        ScanFolder(@"C:\Windows\LiveKernelReports\WATCHDOG", "*.dmp", CrashEventSource.LiveKernelReport, cutoff, events, notes, symbolResolver, ct);
        ScanSingleFile(@"C:\Windows\MEMORY.DMP", CrashEventSource.Minidump, cutoff, events, notes);

        if (events.Count == 0 && notes.Count == 0)
            notes.Add("Nenhum arquivo .dmp encontrado no periodo (verifique se CrashDumpEnabled/Pagefile estao ativos).");

        var availability = notes.Any(n => n.Contains("Acesso negado", StringComparison.OrdinalIgnoreCase))
            ? (events.Count > 0 ? CollectorAvailability.Partial : CollectorAvailability.Unavailable)
            : CollectorAvailability.Ok;

        return new CollectorResult<IReadOnlyList<CrashEvent>>(
            Name,
            availability,
            events.OrderByDescending(e => e.TimestampUtc).ToList(),
            notes.Count > 0 ? string.Join(" | ", notes) : null,
            sw.Elapsed);
    }

    private void ScanFolder(
        string folder,
        string pattern,
        CrashEventSource source,
        DateTimeOffset cutoff,
        List<CrashEvent> sink,
        List<string> notes,
        OptInSymbolResolver symbolResolver,
        CancellationToken ct)
    {
        if (!Directory.Exists(folder)) return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, pattern))
            {
                ct.ThrowIfCancellationRequested();
                var fi = new FileInfo(file);
                var ts = new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero);
                if (ts < cutoff) continue;

                using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var parsed = MinidumpBinaryParser.Parse(fs, fi.Name, ts);
                if (parsed is null) continue;

                string? pdbModule = allowOnlineSymbols
                    ? symbolResolver.TryResolveSuspectModule(file, ct)
                    : null;

                var suspect = pdbModule ?? parsed.SuspectDrivers.FirstOrDefault();
                sink.Add(BuildCrashEvent(parsed, source, suspect, file));
            }
        }
        catch (UnauthorizedAccessException)
        {
            notes.Add($"Acesso negado em {folder} (execute como Administrador).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notes.Add($"Erro em {folder}: {ex.Message}");
        }
    }

    private static void ScanSingleFile(
        string filePath,
        CrashEventSource source,
        DateTimeOffset cutoff,
        List<CrashEvent> sink,
        List<string> notes)
    {
        if (!File.Exists(filePath)) return;

        try
        {
            var fi = new FileInfo(filePath);
            var ts = new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero);
            if (ts < cutoff) return;

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var parsed = MinidumpBinaryParser.Parse(fs, fi.Name, ts);
            if (parsed is not null)
                sink.Add(BuildCrashEvent(parsed, source, parsed.SuspectDrivers.FirstOrDefault(), filePath));
        }
        catch (UnauthorizedAccessException)
        {
            notes.Add($"Acesso negado em {filePath}.");
        }
        catch (Exception ex)
        {
            notes.Add($"Erro em {filePath}: {ex.Message}");
        }
    }

    private static CrashEvent BuildCrashEvent(ParsedDumpInfo parsed, CrashEventSource source, string? suspect, string fullPath)
    {
        var codeHex = $"0x{parsed.BugCheckCode:X}";
        var summary = parsed.BugCheckCode > 0
            ? $"Dump {parsed.FileName}: {parsed.BugCheckName} ({codeHex})"
            : $"Dump {parsed.FileName}: {parsed.BugCheckName}";

        var meta = new Dictionary<string, string>
        {
            ["BugCheckCode"] = codeHex,
            ["BugCheckName"] = parsed.BugCheckName,
            ["Parameter1"] = $"0x{parsed.Parameter1:X}",
            ["FilePath"] = fullPath
        };

        return new CrashEvent(
            Id: $"{source}:{parsed.FileName}:{parsed.TimestampUtc.UtcTicks}",
            TimestampUtc: parsed.TimestampUtc,
            Source: source,
            ProviderName: parsed.Signature,
            EventId: (int)parsed.BugCheckCode,
            Severity: EventSeverity.Critical,
            Summary: summary,
            Details: $"Params=0x{parsed.Parameter1:X}, 0x{parsed.Parameter2:X}; Drivers={string.Join(", ", parsed.SuspectDrivers)}",
            ModuleOrDriver: suspect,
            Metadata: meta);
    }
}
