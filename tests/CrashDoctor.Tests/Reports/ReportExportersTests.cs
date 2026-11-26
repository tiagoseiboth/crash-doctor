using System.Text.Json;
using CrashDoctor.Core.Models;
using CrashDoctor.Reports;
using Xunit;

namespace CrashDoctor.Tests.Reports;

public sealed class ReportExportersTests
{
    [Fact]
    public void Exporters_ProduceValidJsonMarkdownAndSelfContainedHtml()
    {
        var t0 = DateTimeOffset.UtcNow;
        var samples = new[]
        {
            new TelemetrySample(t0.AddSeconds(-15), 55, 45, 20, 48, 56, 30, 10, 50, 12.04, 5.01, 3.31, 12.03, true, []),
            new TelemetrySample(t0.AddSeconds(-5), 81, 115, 90, 76, 92, 240, 99, 72, 11.30, 4.97, 3.29, 11.28, true, [])
        };
        var kp = new CrashEvent("kp1", t0, CrashEventSource.SystemLog, "Kernel-Power", 41, EventSeverity.Critical, "Sudden shutdown");
        var report = new DiagnosticReport(
            t0,
            new HardwareSummary("Windows 11 <script>alert(1)</script>", "F12", "Ryzen 7", "32 GB", false, true, [], []),
            [], [],
            [new CrashTimelineCluster(t0, kp, [], samples)],
            [new DiagnosticHypothesis("psu-droop", "Queda de tensao +12V", DiagnosisCategory.PowerSupply, 85, ConfidenceLevel.High, "Queda sob carga", [], ["psu-hardware-checklist"], [])],
            new RailTelemetrySummary(11.30, 12.05, 12.04, 11.30, 6.15, 4.97, 5.01, 3.29, 3.31, 11.28, true),
            []);

        var json = JsonReportExporter.Export(report);
        var md = MarkdownReportExporter.Export(report);
        var html = HtmlReportExporter.Export(report);

        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Queda de tensao +12V", doc.RootElement.GetProperty("hypotheses")[0].GetProperty("title").GetString());
        Assert.Contains("# Relatorio CrashDoctor", md);
        Assert.Contains("Fonte / PSU", md);
        Assert.Contains("<svg", html);
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.DoesNotContain("https://", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http://", html, StringComparison.OrdinalIgnoreCase);
    }
}
