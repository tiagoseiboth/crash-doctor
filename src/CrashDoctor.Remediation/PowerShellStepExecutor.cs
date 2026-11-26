using System.Diagnostics;

namespace CrashDoctor.Remediation;

public static class PowerShellStepExecutor
{
    public static async Task<(int ExitCode, string Output)> ExecuteAsync(
        string script,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (dryRun)
            return (0, $"[DRY-RUN] {script}");

        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });

        if (proc is null)
            return (-1, "Nao foi possivel iniciar powershell.exe.");

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
        await proc.WaitForExitAsync(cancellationToken);

        var combined = (await stdoutTask + "\n" + await stderrTask).Trim();
        return (proc.ExitCode, combined);
    }
}
