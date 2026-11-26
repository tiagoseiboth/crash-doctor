using CrashDoctor.Core.Models;

namespace CrashDoctor.Engine;

public sealed record DiagnosticInputs(
    HardwareSummary Hardware,
    IReadOnlyList<CollectorResult<int>> CollectorStatuses,
    IReadOnlyList<CrashEvent> Events,
    IReadOnlyList<ConfigAuditItem> ConfigAudit,
    IReadOnlyList<TelemetrySample> TelemetrySamples);

public sealed class DiagnosticOrchestrator(DeclarativeRuleEngine ruleEngine)
{
    public DiagnosticReport Analyze(DiagnosticInputs inputs)
    {
        var clusters = TimelineCorrelator.Correlate(inputs.Events, inputs.TelemetrySamples);
        var psuResult = PsuVoltageAnalyzer.Analyze(inputs.Events, inputs.TelemetrySamples);
        var ruleHypotheses = ruleEngine.Evaluate(inputs.Events, inputs.ConfigAudit, inputs.TelemetrySamples);

        var allHypotheses = new List<DiagnosticHypothesis>(ruleHypotheses);
        if (psuResult.Hypothesis is not null)
            allHypotheses.Add(psuResult.Hypothesis);

        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(psuResult.CoverageWarning))
            warnings.Add(psuResult.CoverageWarning);

        if (inputs.Hardware.IsSafeMode)
            warnings.Add("Executado em Modo de Seguranca: drivers de GPU e alguns servicos WMI podem estar indisponiveis.");

        return new DiagnosticReport(
            GeneratedAtUtc: DateTimeOffset.UtcNow,
            Hardware: inputs.Hardware,
            CollectorStatuses: inputs.CollectorStatuses,
            ConfigAudit: inputs.ConfigAudit,
            TimelineClusters: clusters,
            Hypotheses: allHypotheses.OrderByDescending(h => h.ConfidencePercent).ToList(),
            PsuSummary: psuResult.Summary,
            CoverageWarnings: warnings);
    }
}
