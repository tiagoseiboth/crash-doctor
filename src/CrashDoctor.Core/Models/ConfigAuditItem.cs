namespace CrashDoctor.Core.Models;

public enum ConfigRiskLevel
{
    Healthy,
    Advisory,
    Risk
}

public sealed record ConfigAuditItem(
    string Key,
    string DisplayName,
    string CurrentValue,
    string RecommendedValue,
    ConfigRiskLevel RiskLevel,
    string Explanation,
    string? SuggestedFixId = null);

public sealed record GpuAdapterInfo(
    string Name,
    string Vendor,
    string DriverVersion,
    string PciBusId,
    bool IsDiscrete);

public sealed record StorageHealthInfo(
    string DeviceName,
    double? TemperatureC,
    int? WearPercent,
    int? ReadErrorsUncorrected,
    int? WriteErrorsUncorrected);

public sealed record HardwareSummary(
    string OsVersion,
    string BiosVersion,
    string CpuName,
    string RamSummary,
    bool IsSafeMode,
    bool IsHvciEnabled,
    IReadOnlyList<GpuAdapterInfo> Gpus,
    IReadOnlyList<StorageHealthInfo> StorageDevices);
