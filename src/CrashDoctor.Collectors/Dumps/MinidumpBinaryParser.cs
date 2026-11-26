using System.Text;
using System.Text.RegularExpressions;

namespace CrashDoctor.Collectors.Dumps;

public sealed record ParsedDumpInfo(
    string FileName,
    DateTimeOffset TimestampUtc,
    string Signature,
    uint BugCheckCode,
    string BugCheckName,
    ulong Parameter1,
    ulong Parameter2,
    ulong Parameter3,
    ulong Parameter4,
    IReadOnlyList<string> SuspectDrivers);

public static partial class MinidumpBinaryParser
{
    private static readonly IReadOnlyDictionary<uint, string> BugCheckNames = new Dictionary<uint, string>
    {
        [0x0A] = "IRQL_NOT_LESS_OR_EQUAL",
        [0x1A] = "MEMORY_MANAGEMENT",
        [0x3B] = "SYSTEM_SERVICE_EXCEPTION",
        [0x50] = "PAGE_FAULT_IN_NONPAGED_AREA",
        [0x7E] = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED",
        [0x9F] = "DRIVER_POWER_STATE_FAILURE",
        [0x116] = "VIDEO_TDR_FAILURE",
        [0x117] = "VIDEO_TDR_TIMEOUT_DETECTED",
        [0x119] = "VIDEO_SCHEDULER_INTERNAL_ERROR",
        [0x124] = "WHEA_UNCORRECTABLE_ERROR",
        [0x133] = "DPC_WATCHDOG_VIOLATION",
        [0x139] = "KERNEL_SECURITY_CHECK_FAILURE",
        [0xEF] = "CRITICAL_PROCESS_DIED"
    };

    private static readonly HashSet<string> CommonSystemDrivers = new(StringComparer.OrdinalIgnoreCase)
    {
        "ntoskrnl.sys", "hal.sys", "win32k.sys", "win32kbase.sys", "win32kfull.sys"
    };

    public static ParsedDumpInfo? Parse(Stream stream, string fileName, DateTimeOffset timestampUtc)
    {
        var maxRead = (int)Math.Min(stream.Length, 256 * 1024);
        if (maxRead < 16) return null;

        var buf = new byte[maxRead];
        var read = stream.Read(buf, 0, maxRead);
        if (read < 16) return null;

        var sig8 = Encoding.ASCII.GetString(buf, 0, Math.Min(8, read));
        var sig4 = Encoding.ASCII.GetString(buf, 0, Math.Min(4, read));

        if (sig8 == "PAGEDU64" && read >= 0x60)
        {
            var code = BitConverter.ToUInt32(buf, 0x38);
            var p1 = BitConverter.ToUInt64(buf, 0x40);
            var p2 = BitConverter.ToUInt64(buf, 0x48);
            var p3 = BitConverter.ToUInt64(buf, 0x50);
            var p4 = BitConverter.ToUInt64(buf, 0x58);
            var drivers = ExtractSysModules(buf, read);
            var name = BugCheckNames.GetValueOrDefault(code, $"BUGCHECK_0x{code:X}");
            return new ParsedDumpInfo(fileName, timestampUtc, "PAGEDU64", code, name, p1, p2, p3, p4, drivers);
        }

        if (sig4 == "MDMP" && read >= 32)
        {
            var drivers = ExtractSysModules(buf, read);
            return new ParsedDumpInfo(fileName, timestampUtc, "MDMP", 0, "LIVE_KERNEL_OR_USER_MINIDUMP", 0, 0, 0, 0, drivers);
        }

        return null;
    }

    private static IReadOnlyList<string> ExtractSysModules(byte[] buf, int length)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var asciiText = Encoding.Latin1.GetString(buf, 0, length);
        foreach (Match m in SysModuleRegex().Matches(asciiText))
        {
            if (!CommonSystemDrivers.Contains(m.Value))
                found.Add(m.Value);
        }

        var utf16Text = Encoding.Unicode.GetString(buf, 0, length - (length % 2));
        foreach (Match m in SysModuleRegex().Matches(utf16Text))
        {
            if (!CommonSystemDrivers.Contains(m.Value))
                found.Add(m.Value);
        }

        return found.Take(15).ToList();
    }

    [GeneratedRegex(@"[A-Za-z0-9_\-]{2,40}\.sys", RegexOptions.IgnoreCase)]
    private static partial Regex SysModuleRegex();
}
