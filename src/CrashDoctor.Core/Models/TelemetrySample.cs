namespace CrashDoctor.Core.Models;

public enum SensorCategory
{
    Temperature,
    Voltage,
    Power,
    Clock,
    Load,
    Fan,
    Data,
    Other
}

public sealed record SensorReading(
    string Provider,
    string HardwareName,
    string SensorName,
    SensorCategory Category,
    double Value,
    string Unit,
    string? HardwareId = null);

public sealed record TelemetrySample(
    DateTimeOffset TimestampUtc,
    double? CpuTempC,
    double? CpuPowerW,
    double? CpuLoadPercent,
    double? GpuEdgeTempC,
    double? GpuHotspotTempC,
    double? GpuPowerW,
    double? GpuLoadPercent,
    double? VrmTempC,
    double? Rail12V,
    double? Rail5V,
    double? Rail3V3,
    double? GpuInput12V,
    bool HasAtxVoltageCoverage,
    IReadOnlyList<SensorReading> RawReadings);

public sealed record RailTelemetrySummary(
    double? Min12V,
    double? Max12V,
    double? Idle12V,
    double? Load12V,
    double? DroopPercent12V,
    double? Min5V,
    double? Max5V,
    double? Min3V3,
    double? Max3V3,
    double? MinGpuInput12V,
    bool HasAtxVoltageCoverage);
