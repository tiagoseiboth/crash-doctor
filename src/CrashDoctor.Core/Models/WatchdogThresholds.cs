namespace CrashDoctor.Core.Models;

public sealed record WatchdogThresholds(
    double MaxCpuTempC = 92.0,
    double MaxGpuEdgeTempC = 88.0,
    double MaxGpuHotspotTempC = 102.0,
    double MaxVrmTempC = 100.0,
    double MinRail12V = 11.45)
{
    public const double Atx12VMin = 11.40;
    public const double Atx12VMax = 12.60;
    public const double Atx5VMin = 4.75;
    public const double Atx5VMax = 5.25;
    public const double Atx3V3Min = 3.135;
    public const double Atx3V3Max = 3.465;
    public const double MaxAllowedDroopPercent = 3.5;

    public static WatchdogThresholds Default { get; } = new();
}
