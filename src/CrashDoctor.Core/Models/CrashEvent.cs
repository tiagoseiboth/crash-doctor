namespace CrashDoctor.Core.Models;

public enum CrashEventSource
{
    SystemLog,
    ApplicationLog,
    WerReport,
    Minidump,
    LiveKernelReport,
    SystemConfig,
    Telemetry
}

public enum EventSeverity
{
    Info,
    Warning,
    Error,
    Critical
}

public sealed record KernelPower41Details(
    int BugcheckCode,
    long PowerButtonTimestamp,
    bool SleepInProgress)
{
    public bool IsSuddenPowerLossSignature => BugcheckCode == 0 && PowerButtonTimestamp == 0 && !SleepInProgress;
}

public sealed record CrashEvent(
    string Id,
    DateTimeOffset TimestampUtc,
    CrashEventSource Source,
    string ProviderName,
    int EventId,
    EventSeverity Severity,
    string Summary,
    string? Details = null,
    string? ModuleOrDriver = null,
    KernelPower41Details? KernelPower41 = null,
    IReadOnlyDictionary<string, string>? Metadata = null);
