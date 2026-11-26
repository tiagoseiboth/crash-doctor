namespace CrashDoctor.Core.Models;

public enum FixRiskLevel
{
    Low,
    Medium,
    RequiresReboot
}

public enum FixStepKind
{
    RegistrySet,
    PowerShellCommand,
    GuidanceOnly
}

public sealed record FixStep(
    FixStepKind Kind,
    string Description,
    string? RegistryHive = null,
    string? RegistrySubKey = null,
    string? RegistryValueName = null,
    string? RegistryValueKind = null,
    string? RegistryTargetValue = null,
    string? PowerShellApply = null,
    string? PowerShellRollback = null);

public sealed record FixAction(
    string Id,
    string Title,
    DiagnosisCategory Category,
    FixRiskLevel RiskLevel,
    bool RequiresReboot,
    string Rationale,
    IReadOnlyList<FixStep> Steps,
    bool GuidanceOnly = false);

public sealed record RegistryBackupEntry(
    string Hive,
    string SubKey,
    string ValueName,
    bool DidNotExist,
    string? PreviousValueKind,
    string? PreviousValueSerialized);

public sealed record RollbackSnapshot(
    string SnapshotId,
    string FixId,
    string FixTitle,
    DateTimeOffset AppliedAtUtc,
    bool RestorePointCreated,
    string? RestorePointNote,
    IReadOnlyList<RegistryBackupEntry> RegistryBackups,
    IReadOnlyList<string> PowerShellRollbackCommands);

public sealed record FixExecutionResult(
    string FixId,
    bool Success,
    string? SnapshotPath,
    string OutputLog,
    string? ErrorMessage = null);
