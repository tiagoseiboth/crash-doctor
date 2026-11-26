using System.Diagnostics;
using System.Text.RegularExpressions;

namespace CrashDoctor.Collectors.Dumps;

public sealed partial class OptInSymbolResolver(string symbolCacheDirectory)
{
    private static readonly string[] CdbCandidatePaths =
    [
        @"C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe",
        @"C:\Program Files\Windows Kits\10\Debuggers\x64\cdb.exe"
    ];

    public string? TryResolveSuspectModule(string dumpFilePath, CancellationToken cancellationToken)
    {
        var cdbPath = CdbCandidatePaths.FirstOrDefault(File.Exists);
        if (cdbPath is null || !File.Exists(dumpFilePath)) return null;

        try
        {
            Directory.CreateDirectory(symbolCacheDirectory);
            var symPath = $"srv*{symbolCacheDirectory}*https://msdl.microsoft.com/download/symbols";
            var psi = new ProcessStartInfo
            {
                FileName = cdbPath,
                Arguments = $"-z \"{dumpFilePath}\" -y \"{symPath}\" -c \"!analyze -v; q\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return null;

            using var reg = cancellationToken.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(true); } catch { }
            });

            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(15000);
            var match = ModuleNameRegex().Match(output);
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"MODULE_NAME:\s*([A-Za-z0-9_\-\.]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ModuleNameRegex();
}
