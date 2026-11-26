namespace CrashDoctor.Core.Models;

public enum DiagnosisCategory
{
    PowerSupply,
    GpuDriver,
    CpuOcWhea,
    MemoryRam,
    StorageNvme,
    ThermalVrm,
    OsConfiguration
}

public enum ConfidenceLevel
{
    Low,
    Medium,
    High
}

public sealed record DiagnosticEvidence(
    DateTimeOffset? TimestampUtc,
    string Source,
    string Description);

public sealed record DiagnosticHypothesis(
    string RuleId,
    string Title,
    DiagnosisCategory Category,
    int ConfidencePercent,
    ConfidenceLevel ConfidenceLevel,
    string Summary,
    IReadOnlyList<DiagnosticEvidence> Evidences,
    IReadOnlyList<string> SuggestedFixIds,
    IReadOnlyList<string> HardwareGuidance);

public sealed record CrashTimelineCluster(
    DateTimeOffset AnchorTimestampUtc,
    CrashEvent PrimaryEvent,
    IReadOnlyList<CrashEvent> CorrelatedEvents,
    IReadOnlyList<TelemetrySample> PreCrashSamples);

public sealed record DiagnosticReport(
    DateTimeOffset GeneratedAtUtc,
    HardwareSummary Hardware,
    IReadOnlyList<CollectorResult<int>> CollectorStatuses,
    IReadOnlyList<ConfigAuditItem> ConfigAudit,
    IReadOnlyList<CrashTimelineCluster> TimelineClusters,
    IReadOnlyList<DiagnosticHypothesis> Hypotheses,
    RailTelemetrySummary? PsuSummary,
    IReadOnlyList<string> CoverageWarnings);
