using CrashDoctor.Core.Models;
using CrashDoctor.Core.Security;
using Xunit;

namespace CrashDoctor.Tests.Core;

public sealed class AntiCheatGuardAndThresholdsTests
{
    [Theory]
    [InlineData("vgc", true)]
    [InlineData("vgtray.exe", true)]
    [InlineData("FACEITService", true)]
    [InlineData("notepad.exe", false)]
    public void IsProtectedProcessName_IdentifiesAntiCheatProcesses(string processName, bool expected)
    {
        Assert.Equal(expected, AntiCheatGuard.IsProtectedProcessName(processName));
    }

    [Theory]
    [InlineData("WinRing0_1_2_0", true)]
    [InlineData("PawnIO", true)]
    [InlineData("nvlddmkm", false)]
    public void IsFlaggedKernelDriver_IdentifiesDriversBlockedByAntiCheat(string driverName, bool expected)
    {
        Assert.Equal(expected, AntiCheatGuard.IsFlaggedKernelDriver(driverName));
    }

    [Fact]
    public void WatchdogThresholds_DefaultValuesMatchDesignSpecification()
    {
        var t = WatchdogThresholds.Default;
        Assert.Equal(92.0, t.MaxCpuTempC);
        Assert.Equal(88.0, t.MaxGpuEdgeTempC);
        Assert.Equal(102.0, t.MaxGpuHotspotTempC);
        Assert.Equal(100.0, t.MaxVrmTempC);
        Assert.Equal(11.45, t.MinRail12V);
        Assert.Equal(11.40, WatchdogThresholds.Atx12VMin);
        Assert.Equal(12.60, WatchdogThresholds.Atx12VMax);
        Assert.Equal(4.75, WatchdogThresholds.Atx5VMin);
        Assert.Equal(5.25, WatchdogThresholds.Atx5VMax);
        Assert.Equal(3.135, WatchdogThresholds.Atx3V3Min);
        Assert.Equal(3.465, WatchdogThresholds.Atx3V3Max);
    }
}
