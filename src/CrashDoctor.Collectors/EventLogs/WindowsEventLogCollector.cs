using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.EventLogs;

public sealed class WindowsEventLogCollector(int daysBack = 14) : ICollector<IReadOnlyList<CrashEvent>>
{
    public string Name => "Windows Event Logs";

    public async Task<CollectorResult<IReadOnlyList<CrashEvent>>> CollectAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

        try
        {
            return await Task.Run(() => ReadLogs(timeoutCts.Token, sw), timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new CollectorResult<IReadOnlyList<CrashEvent>>(
                Name,
                CollectorAvailability.Partial,
                [],
                "Tempo limite (8s) atingido ao consultar Event Logs.",
                sw.Elapsed);
        }
        catch (Exception ex)
        {
            return new CollectorResult<IReadOnlyList<CrashEvent>>(
                Name,
                CollectorAvailability.Unavailable,
                [],
                $"Falha ao ler Event Logs: {ex.Message}",
                sw.Elapsed);
        }
    }

    private CollectorResult<IReadOnlyList<CrashEvent>> ReadLogs(CancellationToken ct, Stopwatch sw)
    {
        var results = new List<CrashEvent>();
        var notes = new List<string>();
        var msWindow = Math.Max(1, daysBack) * 24L * 60L * 60L * 1000L;

        var systemXPath =
            $"*[System[TimeCreated[timediff(@SystemTime) <= {msWindow}] and (" +
            "(Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or " +
            "(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001) or " +
            "(Provider[@Name='BugCheck'] and EventID=1001) or " +
            "(Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=17 or EventID=18 or EventID=19 or EventID=20 or EventID=46 or EventID=47)) or " +
            "(Provider[@Name='Display'] and EventID=4101) or " +
            "((Provider[@Name='Disk'] or Provider[@Name='stornvme'] or Provider[@Name='Ntfs'] or Provider[@Name='volmgr']) and (Level=1 or Level=2 or Level=3))" +
            ")]]";

        var appXPath =
            $"*[System[TimeCreated[timediff(@SystemTime) <= {msWindow}] and " +
            "((Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002))" +
            "]]";

        ReadChannel("System", systemXPath, CrashEventSource.SystemLog, 250, results, notes, ct);
        ReadChannel("Application", appXPath, CrashEventSource.ApplicationLog, 150, results, notes, ct);

        var availability = notes.Count == 0
            ? CollectorAvailability.Ok
            : results.Count > 0 ? CollectorAvailability.Partial : CollectorAvailability.Unavailable;

        return new CollectorResult<IReadOnlyList<CrashEvent>>(
            Name,
            availability,
            results.OrderByDescending(e => e.TimestampUtc).ToList(),
            notes.Count > 0 ? string.Join(" | ", notes) : null,
            sw.Elapsed);
    }

    private static void ReadChannel(
        string logName,
        string xPath,
        CrashEventSource source,
        int maxEvents,
        List<CrashEvent> sink,
        List<string> notes,
        CancellationToken ct)
    {
        try
        {
            var query = new EventLogQuery(logName, PathType.LogName, xPath) { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            int count = 0;
            while (count < maxEvents)
            {
                ct.ThrowIfCancellationRequested();
                using var record = reader.ReadEvent();
                if (record is null) break;

                var xml = record.ToXml();
                var parsed = EventXmlParser.Parse(xml, source);
                if (parsed is not null)
                {
                    sink.Add(parsed);
                    count++;
                }
            }
        }
        catch (EventLogNotFoundException)
        {
            notes.Add($"Canal {logName} nao encontrado.");
        }
        catch (UnauthorizedAccessException)
        {
            notes.Add($"Sem permissao para ler canal {logName} (execute como Administrador).");
        }
        catch (EventLogException ex)
        {
            notes.Add($"Erro ao consultar {logName}: {ex.Message}");
        }
    }
}
