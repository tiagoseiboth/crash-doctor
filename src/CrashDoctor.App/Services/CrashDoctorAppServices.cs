using System.IO;
using CrashDoctor.Collectors.Audit;
using CrashDoctor.Collectors.Dumps;
using CrashDoctor.Collectors.EventLogs;
using CrashDoctor.Collectors.Sensors;
using CrashDoctor.Core.Models;
using CrashDoctor.Engine;
using CrashDoctor.Recorder;
using CrashDoctor.Remediation;
using CrashDoctor.Reports;

namespace CrashDoctor.App.Services;

public sealed class CrashDoctorAppServices : IAsyncDisposable
{
    public string BaseDirectory { get; }
    public string RulesPath { get; }
    public string FixesCatalogPath { get; }
    public string DatabasePath { get; }
    public string RollbackDirectory { get; }
    public SensorAggregator Sensors { get; }
    public TelemetrySample? LastLiveSample { get; private set; }
    public SqliteTelemetryStore TelemetryStore { get; }
    public BlackBoxRecorderService Recorder { get; }
    public RemediationManager Remediation { get; }

    public CrashDoctorAppServices(string? baseDirectory = null)
    {
        BaseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        RulesPath = ResolveAssetPath("rules", "default-rules.json");
        FixesCatalogPath = ResolveAssetPath("fixes", "catalog.json");

        var dataDir = Path.Combine(BaseDirectory, "data");
        Directory.CreateDirectory(dataDir);
        DatabasePath = Path.Combine(dataDir, "blackbox.db");
        RollbackDirectory = Path.Combine(BaseDirectory, "rollback");

        Sensors = SensorAggregator.CreateDefault();
        TelemetryStore = new SqliteTelemetryStore(DatabasePath);
        Recorder = new BlackBoxRecorderService(ct => Sensors.SampleAsync(ct), TelemetryStore);
        Remediation = new RemediationManager(RollbackDirectory);
    }

    public async Task<DiagnosticReport> RunFullScanAsync(
        int daysBack,
        bool allowOnlineSymbols,
        CancellationToken cancellationToken)
    {
        await TelemetryStore.InitializeAsync(cancellationToken);

        var eventCollector = new WindowsEventLogCollector(daysBack);
        var werCollector = new WerReportCollector(daysBack);
        var dumpCollector = new MinidumpCollector(Math.Max(daysBack, 30), allowOnlineSymbols, Path.Combine(BaseDirectory, "symbols"));
        var configCollector = new SystemConfigCollector();

        var evTask = eventCollector.CollectAsync(cancellationToken);
        var werTask = werCollector.CollectAsync(cancellationToken);
        var dumpTask = dumpCollector.CollectAsync(cancellationToken);
        var cfgTask = configCollector.CollectAsync(cancellationToken);
        var liveSampleTask = Sensors.SampleAsync(cancellationToken);
        var historyTask = TelemetryStore.QueryRangeAsync(DateTimeOffset.UtcNow.AddHours(-48), DateTimeOffset.UtcNow, cancellationToken);

        await Task.WhenAll(evTask, werTask, dumpTask, cfgTask, liveSampleTask, historyTask);

        var evRes = await evTask;
        var werRes = await werTask;
        var dumpRes = await dumpTask;
        var cfgRes = await cfgTask;
        var liveSample = await liveSampleTask;
        LastLiveSample = liveSample;
        var history = await historyTask;

        var allEvents = new List<CrashEvent>();
        allEvents.AddRange(evRes.Data);
        allEvents.AddRange(werRes.Data);
        allEvents.AddRange(dumpRes.Data);
        allEvents.AddRange(cfgRes.Data.AuditEvents);

        var samples = history.ToList();
        samples.Add(liveSample);

        var statuses = new List<CollectorResult<int>>
        {
            new(evRes.CollectorName, evRes.Availability, evRes.Data.Count, evRes.DiagnosticNote, evRes.Duration),
            new(werRes.CollectorName, werRes.Availability, werRes.Data.Count, werRes.DiagnosticNote, werRes.Duration),
            new(dumpRes.CollectorName, dumpRes.Availability, dumpRes.Data.Count, dumpRes.DiagnosticNote, dumpRes.Duration),
            new(cfgRes.CollectorName, cfgRes.Availability, cfgRes.Data.ConfigAudit.Count, cfgRes.DiagnosticNote, cfgRes.Duration),
            new("Sensores User-Mode (HWiNFO/GPU/WMI)",
                liveSample.RawReadings.Count > 0 ? CollectorAvailability.Ok : CollectorAvailability.Unavailable,
                liveSample.RawReadings.Count,
                Sensors.GetStatusSummary())
        };

        var ruleEngine = DeclarativeRuleEngine.LoadFromFile(RulesPath);
        var orchestrator = new DiagnosticOrchestrator(ruleEngine);

        return orchestrator.Analyze(new DiagnosticInputs(
            cfgRes.Data.Hardware,
            statuses,
            allEvents.OrderByDescending(e => e.TimestampUtc).ToList(),
            cfgRes.Data.ConfigAudit,
            samples));
    }

    public async Task<IReadOnlyList<string>> ExportReportAsync(
        DiagnosticReport report,
        IEnumerable<string> formats,
        string outputDirectory,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDirectory);
        var written = new List<string>();

        foreach (var fmt in formats.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            switch (fmt.Trim().ToLowerInvariant())
            {
                case "json":
                {
                    var path = Path.Combine(outputDirectory, "crashdoctor-report.json");
                    await File.WriteAllTextAsync(path, JsonReportExporter.Export(report), cancellationToken);
                    written.Add(path);
                    break;
                }
                case "md" or "markdown":
                {
                    var path = Path.Combine(outputDirectory, "crashdoctor-report.md");
                    await File.WriteAllTextAsync(path, MarkdownReportExporter.Export(report), cancellationToken);
                    written.Add(path);
                    break;
                }
                case "html":
                {
                    var path = Path.Combine(outputDirectory, "crashdoctor-report.html");
                    await File.WriteAllTextAsync(path, HtmlReportExporter.Export(report), cancellationToken);
                    written.Add(path);
                    break;
                }
            }
        }

        return written;
    }

    public async Task<int> ImportHWiNFOCsvAsync(string csvPath, CancellationToken cancellationToken)
    {
        await TelemetryStore.InitializeAsync(cancellationToken);
        var samples = HWiNFOCsvImporter.ImportFile(csvPath);
        foreach (var sample in samples)
            await TelemetryStore.AppendAsync(sample, cancellationToken);
        return samples.Count;
    }

    private string ResolveAssetPath(string folder, string fileName)
    {
        var direct = Path.Combine(BaseDirectory, folder, fileName);
        if (File.Exists(direct)) return direct;

        var dir = new DirectoryInfo(BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, folder, fileName);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        return direct;
    }

    public async ValueTask DisposeAsync()
    {
        await Recorder.DisposeAsync();
        await TelemetryStore.DisposeAsync();
    }
}
