using System.Diagnostics;

namespace CrashDoctor.Recorder;

public static class ScheduledTaskHelper
{
    public const string TaskName = "CrashDoctor_BlackBox";

    public static bool IsRegistered()
    {
        var (code, _) = RunSchtasks($"/Query /TN \"{TaskName}\"");
        return code == 0;
    }

    public static (bool Success, string Output) RegisterOnLogon(string exePath)
    {
        var args = $"/Create /F /SC ONLOGON /RL HIGHEST /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" recorder start --minimized\"";
        var (code, output) = RunSchtasks(args);
        return (code == 0, output);
    }

    public static (bool Success, string Output) Unregister()
    {
        var (code, output) = RunSchtasks($"/Delete /F /TN \"{TaskName}\"");
        return (code == 0, output);
    }

    private static (int ExitCode, string Output) RunSchtasks(string arguments)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return (-1, "Falha ao iniciar schtasks.exe");
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(5000);
            return (proc.ExitCode, string.IsNullOrWhiteSpace(stdout) ? stderr : stdout);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
