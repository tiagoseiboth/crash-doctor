using System.Text;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Reports;

public static class MarkdownReportExporter
{
    public static string Export(DiagnosticReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Relatorio CrashDoctor");
        sb.AppendLine();
        sb.AppendLine($"- **Gerado em (UTC):** {report.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"- **SO:** {report.Hardware.OsVersion}");
        sb.AppendLine($"- **CPU:** {report.Hardware.CpuName}");
        sb.AppendLine($"- **RAM:** {report.Hardware.RamSummary}");
        sb.AppendLine($"- **BIOS:** {report.Hardware.BiosVersion}");
        sb.AppendLine($"- **Modo de Seguranca:** {(report.Hardware.IsSafeMode ? "Sim" : "Nao")} | **HVCI:** {(report.Hardware.IsHvciEnabled ? "Ativo" : "Inativo")}");
        sb.AppendLine();

        if (report.CoverageWarnings.Count > 0)
        {
            sb.AppendLine("## Avisos de Cobertura");
            foreach (var w in report.CoverageWarnings)
                sb.AppendLine($"- {w}");
            sb.AppendLine();
        }

        sb.AppendLine("## Hipoteses Ranqueadas");
        if (report.Hypotheses.Count == 0)
        {
            sb.AppendLine("Nenhuma anomalia critica detectada na janela analisada.");
        }
        else
        {
            sb.AppendLine("| Confianca | Categoria | Titulo | Correcoes Sugeridas |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var h in report.Hypotheses)
            {
                var fixes = h.SuggestedFixIds.Count > 0 ? string.Join(", ", h.SuggestedFixIds) : "-";
                sb.AppendLine($"| {h.ConfidencePercent}% ({h.ConfidenceLevel}) | {h.Category} | {h.Title} | {fixes} |");
            }
        }
        sb.AppendLine();

        sb.AppendLine("## Fonte / PSU & Tensoes");
        if (report.PsuSummary is { HasAtxVoltageCoverage: true } psu)
        {
            sb.AppendLine($"- **+12V:** Min `{psu.Min12V:F3}V` | Max `{psu.Max12V:F3}V` | Idle `{psu.Idle12V:F3}V` | Carga `{psu.Load12V:F3}V` | Droop `{psu.DroopPercent12V:F2}%`");
            sb.AppendLine($"- **+5V:** Min `{psu.Min5V:F3}V` | Max `{psu.Max5V:F3}V`");
            sb.AppendLine($"- **+3.3V:** Min `{psu.Min3V3:F3}V` | Max `{psu.Max3V3:F3}V`");
            if (psu.MinGpuInput12V.HasValue)
                sb.AppendLine($"- **GPU 12V Input Min:** `{psu.MinGpuInput12V:F3}V`");
        }
        else
        {
            sb.AppendLine("Cobertura de trilhas ATX (+12V/+5V/+3.3V) indisponivel nesta coleta.");
        }
        sb.AppendLine();

        sb.AppendLine("## Auditoria de Configuracoes");
        if (report.ConfigAudit.Count > 0)
        {
            sb.AppendLine("| Configuracao | Atual | Recomendado | Nivel |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var c in report.ConfigAudit)
                sb.AppendLine($"| {c.DisplayName} | {c.CurrentValue} | {c.RecommendedValue} | {c.RiskLevel} |");
        }

        return sb.ToString();
    }
}
