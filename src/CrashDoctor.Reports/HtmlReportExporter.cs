using System.Globalization;
using System.Net;
using System.Text;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Reports;

public static class HtmlReportExporter
{
    public static string Export(DiagnosticReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"pt-BR\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"utf-8\" />");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        sb.AppendLine("<title>Relatorio CrashDoctor</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("""
            body { font-family: 'Segoe UI', system-ui, sans-serif; background: #0f141c; color: #e6edf3; margin: 0; padding: 24px; }
            .container { max-width: 1080px; margin: 0 auto; }
            .card { background: #161d27; border: 1px solid #273244; border-radius: 10px; padding: 18px; margin-bottom: 18px; }
            h1, h2 { margin-top: 0; color: #7dd3fc; }
            .badge { display: inline-block; padding: 3px 10px; border-radius: 999px; font-size: 12px; font-weight: 600; }
            .high { background: #7f1d1d; color: #fecaca; }
            .medium { background: #78350f; color: #fde68a; }
            .low { background: #1e3a5f; color: #bfdbfe; }
            table { width: 100%; border-collapse: collapse; margin-top: 8px; }
            th, td { text-align: left; padding: 8px 10px; border-bottom: 1px solid #273244; font-size: 14px; }
            th { color: #94a3b8; }
            .warn { background: #451a03; border-color: #b45309; color: #fde68a; }
            svg { width: 100%; height: 150px; background: #0b1017; border-radius: 8px; border: 1px solid #273244; }
            """);
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body><div class=\"container\">");

        sb.AppendLine($"<h1>Relatorio CrashDoctor</h1>");
        sb.AppendLine($"<p>Gerado em (UTC): {E(report.GeneratedAtUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))}</p>");

        sb.AppendLine("<div class=\"card\"><h2>Sistema & Hardware</h2><ul>");
        sb.AppendLine($"<li><strong>SO:</strong> {E(report.Hardware.OsVersion)}</li>");
        sb.AppendLine($"<li><strong>CPU:</strong> {E(report.Hardware.CpuName)}</li>");
        sb.AppendLine($"<li><strong>RAM:</strong> {E(report.Hardware.RamSummary)}</li>");
        sb.AppendLine($"<li><strong>BIOS:</strong> {E(report.Hardware.BiosVersion)}</li>");
        sb.AppendLine("</ul></div>");

        if (report.CoverageWarnings.Count > 0)
        {
            sb.AppendLine("<div class=\"card warn\"><h2>Avisos de Cobertura</h2><ul>");
            foreach (var w in report.CoverageWarnings)
                sb.AppendLine($"<li>{E(w)}</li>");
            sb.AppendLine("</ul></div>");
        }

        sb.AppendLine("<div class=\"card\"><h2>Hipoteses Ranqueadas</h2>");
        if (report.Hypotheses.Count == 0)
        {
            sb.AppendLine("<p>Nenhuma anomalia critica identificada.</p>");
        }
        else
        {
            foreach (var h in report.Hypotheses)
            {
                var cls = h.ConfidenceLevel switch
                {
                    ConfidenceLevel.High => "high",
                    ConfidenceLevel.Medium => "medium",
                    _ => "low"
                };
                sb.AppendLine($"<div style=\"margin-bottom:14px;\"><span class=\"badge {cls}\">{h.ConfidencePercent}% ({E(h.ConfidenceLevel.ToString())})</span> <strong>{E(h.Title)}</strong>");
                sb.AppendLine($"<p>{E(h.Summary)}</p><ul>");
                foreach (var ev in h.Evidences)
                    sb.AppendLine($"<li>[{E(ev.Source)}] {E(ev.Description)}</li>");
                sb.AppendLine("</ul></div>");
            }
        }
        sb.AppendLine("</div>");

        sb.AppendLine("<div class=\"card\"><h2>Fonte (PSU) & Telemetria Pre-Crash (+12V)</h2>");
        if (report.PsuSummary is { HasAtxVoltageCoverage: true } psu)
        {
            sb.AppendLine($"<p>+12V Min: <strong>{psu.Min12V:F3}V</strong> | Max: <strong>{psu.Max12V:F3}V</strong> | Droop: <strong>{psu.DroopPercent12V:F2}%</strong></p>");
        }
        else
        {
            sb.AppendLine("<p>Cobertura de trilhas ATX (+12V/+5V/+3.3V) indisponivel.</p>");
        }

        var samples = report.TimelineClusters
            .SelectMany(c => c.PreCrashSamples)
            .Where(s => s.Rail12V.HasValue)
            .OrderBy(s => s.TimestampUtc)
            .ToList();
        sb.AppendLine(RenderRail12VSvg(samples));
        sb.AppendLine("</div>");

        sb.AppendLine("<div class=\"card\"><h2>Auditoria de Configuracoes</h2><table><tr><th>Item</th><th>Atual</th><th>Recomendado</th><th>Status</th></tr>");
        foreach (var item in report.ConfigAudit)
        {
            sb.AppendLine($"<tr><td>{E(item.DisplayName)}</td><td>{E(item.CurrentValue)}</td><td>{E(item.RecommendedValue)}</td><td>{E(item.RiskLevel.ToString())}</td></tr>");
        }
        sb.AppendLine("</table></div>");

        sb.AppendLine("</div></body></html>");
        return sb.ToString();
    }

    private static string RenderRail12VSvg(IReadOnlyList<TelemetrySample> samples)
    {
        if (samples.Count < 2)
            return "<svg viewBox=\"0 0 600 140\"><text x=\"20\" y=\"75\" fill=\"#94a3b8\" font-size=\"14\">Sem serie temporal +12V suficiente para grafico pre-crash.</text></svg>";

        const double width = 600;
        const double height = 140;
        const double minV = 11.0;
        const double maxV = 12.6;

        var points = new List<string>(samples.Count);
        for (int i = 0; i < samples.Count; i++)
        {
            var x = (i / (double)(samples.Count - 1)) * (width - 40) + 20;
            var v = Math.Clamp(samples[i].Rail12V!.Value, minV, maxV);
            var y = height - 20 - ((v - minV) / (maxV - minV)) * (height - 40);
            points.Add(string.Create(CultureInfo.InvariantCulture, $"{x:F1},{y:F1}"));
        }

        var yMinAtx = height - 20 - ((11.40 - minV) / (maxV - minV)) * (height - 40);
        return string.Create(CultureInfo.InvariantCulture,
            $"<svg viewBox=\"0 0 600 140\">" +
            $"<line x1=\"20\" y1=\"{yMinAtx:F1}\" x2=\"580\" y2=\"{yMinAtx:F1}\" stroke=\"#ef4444\" stroke-dasharray=\"4 4\" stroke-width=\"1.5\" />" +
            $"<polyline fill=\"none\" stroke=\"#38bdf8\" stroke-width=\"2.5\" points=\"{string.Join(" ", points)}\" />" +
            $"<text x=\"24\" y=\"18\" fill=\"#94a3b8\" font-size=\"11\">+12V Pre-Crash (linha tracejada = minimo ATX 11.40V)</text>" +
            $"</svg>");
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
