namespace CrashDoctor.Core.Security;

public static class AntiCheatGuard
{
    private static readonly string[] ProtectedProcessPrefixes =
    [
        "vgc",
        "vgtray",
        "valorant",
        "faceitservice",
        "faceitclient",
        "easyanticheat",
        "bedaisy"
    ];

    private static readonly string[] FlaggedDrivers =
    [
        "winring0",
        "pawnio",
        "rtcore64",
        "inpoutx64"
    ];

    public static bool IsProtectedProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        var clean = Path.GetFileNameWithoutExtension(processName.Trim());
        return ProtectedProcessPrefixes.Any(p => clean.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsFlaggedKernelDriver(string? driverName)
    {
        if (string.IsNullOrWhiteSpace(driverName)) return false;
        var clean = Path.GetFileNameWithoutExtension(driverName.Trim());
        return FlaggedDrivers.Any(d => clean.Contains(d, StringComparison.OrdinalIgnoreCase));
    }
}
