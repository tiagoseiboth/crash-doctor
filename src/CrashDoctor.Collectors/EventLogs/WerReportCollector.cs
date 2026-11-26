using System.Diagnostics;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.EventLogs;

public sealed class WerReportCollector(int daysBack = 14) : ICollector<IReadOnlyList<CrashEvent>>
{
    public string Name => "Windows Error Reporting (WER)";

    private static readonly string[] WerDirectories =
    [
        @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
        @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue"
    ];

    private static readonly string[] RelevantEventTypes =
    [
        "BlueScreen",
        "LiveKernelEvent",
        "APPCRASH",
        "AppHang"
    ];

    public Task<CollectorResult<IReadOnlyList<CrashEvent>>> CollectAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        return Task.Run(() => CollectSync(sw, cancellationToken), cancellationToken);
    }

    private CollectorResult<IReadOnlyList<CrashEvent>> CollectSync(Stopwatch sw, CancellationToken ct)
    {
        var events = new List<CrashEvent>();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, daysBack));
        var notes = new List<string>();

        foreach (var root in WerDirectories)
        {
            if (!Directory.Exists(root)) continue;

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    ct.ThrowIfCancellationRequested();
                    var reportFile = Path.Combine(dir, "Report.wer");
                    if (!File.Exists(reportFile)) continue;

                    var info = new FileInfo(reportFile);
                    var ts = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
                    if (ts < cutoff) continue;

                    var parsed = ParseReportWer(reportFile, ts);
                    if (parsed is not null)
                        events.Add(parsed);
                }
            }
            catch (UnauthorizedAccessException)
            {
                notes.Add($"Acesso negado em {root}.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                notes.Add($"Erro em {root}: {ex.Message}");
            }
        }

        var availability = notes.Count == 0
            ? CollectorAvailability.Ok
            : events.Count > 0 ? CollectorAvailability.Partial : CollectorAvailability.Unavailable;

        return new CollectorResult<IReadOnlyList<CrashEvent>>(
            Name,
            availability,
            events.OrderByDescending(e => e.TimestampUtc).Take(100).ToList(),
            notes.Count > 0 ? string.Join(" | ", notes) : null,
            sw.Elapsed);
    }

    internal static CrashEvent? ParseReportWer(string path, DateTimeOffset timestampUtc)
    {
        var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in File.ReadLines(path))
        {
            var idx = rawLine.IndexOf('=');
            if (idx <= 0) continue;
            var key = rawLine[..idx].Trim();
            var val = rawLine[(idx + 1)..].Trim();
            kv[key] = val;
        }

        var eventType = kv.GetValueOrDefault("EventType", "");
        if (!RelevantEventTypes.Any(t => eventType.Contains(t, StringComparison.OrdinalIgnoreCase)))
            return null;

        var appName = kv.GetValueOrDefault("AppName");
        var module = kv.GetValueOrDefault("Sig[3].Value") ?? kv.GetValueOrDefault("FaultModuleName");
        var bucket = kv.GetValueOrDefault("Sig[0].Value");
        var severity = eventType.Contains("BlueScreen", StringComparison.OrdinalIgnoreCase) ||
                       eventType.Contains("LiveKernelEvent", StringComparison.OrdinalIgnoreCase)
            ? EventSeverity.Critical
            : EventSeverity.Warning;

        var summary = string.IsNullOrWhiteSpace(appName)
            ? $"WER {eventType} ({bucket ?? "sem assinatura"})"
            : $"WER {eventType}: {appName}";

        return new CrashEvent(
            Id: $"WER:{Path.GetFileName(Path.GetDirectoryName(path))}:{timestampUtc.UtcTicks}",
            TimestampUtc: timestampUtc,
            Source: CrashEventSource.WerReport,
            ProviderName: "WER",
            EventId: 0,
            Severity: severity,
            Summary: summary,
            Details: $"EventType={eventType}; App={appName}; Bucket={bucket}",
            ModuleOrDriver: module,
            Metadata: kv);
    }
}
