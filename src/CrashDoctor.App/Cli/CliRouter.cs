using System.IO;
using System.Runtime.InteropServices;
using CrashDoctor.App.Services;
using CrashDoctor.Recorder;

namespace CrashDoctor.App.Cli;

public static class CliRouter
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(int dwProcessId);

    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        if (!Console.IsOutputRedirected)
            _ = AttachConsole(AttachParentProcess);

        var options = CliOptions.Parse(args);
        if (!options.IsValid)
        {
            Console.Error.WriteLine($"Erro: {options.ErrorMessage}");
            PrintHelp();
            return 2;
        }

        if (options.Command == CliCommand.Help)
        {
            PrintHelp();
            return 0;
        }

        await using var services = new CrashDoctorAppServices();

        try
        {
            switch (options.Command)
            {
                case CliCommand.Scan:
                {
                    Console.WriteLine($"[CrashDoctor] Executando varredura ({options.DaysBack} dias)...");
                    var report = await services.RunFullScanAsync(options.DaysBack, options.AllowOnlineSymbols, cancellationToken);
                    var files = await services.ExportReportAsync(report, options.ExportFormats, options.OutputDirectory, cancellationToken);
                    Console.WriteLine($"[CrashDoctor] Hipoteses: {report.Hypotheses.Count} | Clusters: {report.TimelineClusters.Count}");
                    foreach (var f in files)
                        Console.WriteLine($"  -> {f}");
                    return 0;
                }

                case CliCommand.ImportHWiNFO:
                {
                    if (!File.Exists(options.InputFile))
                    {
                        Console.Error.WriteLine($"Arquivo CSV nao encontrado: {options.InputFile}");
                        return 1;
                    }
                    var count = await services.ImportHWiNFOCsvAsync(options.InputFile!, cancellationToken);
                    Console.WriteLine($"[CrashDoctor] {count} amostras importadas para Caixa-Preta.");
                    return 0;
                }

                case CliCommand.Recorder:
                    return await HandleRecorderAsync(services, options.RecorderAction!, cancellationToken);

                default:
                    return 2;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[CrashDoctor] Falha: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> HandleRecorderAsync(CrashDoctorAppServices services, string action, CancellationToken ct)
    {
        switch (action)
        {
            case "status":
                var reg = ScheduledTaskHelper.IsRegistered();
                await services.TelemetryStore.InitializeAsync(ct);
                var recent = await services.TelemetryStore.QueryRangeAsync(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow, ct);
                Console.WriteLine($"[Recorder] Tarefa no Logon: {(reg ? "Ativa" : "Inativa")} | Amostras (ultima 1h): {recent.Count}");
                return 0;

            case "register":
            {
                var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "CrashDoctor.exe");
                var (ok, output) = ScheduledTaskHelper.RegisterOnLogon(exe);
                Console.WriteLine(output);
                return ok ? 0 : 1;
            }

            case "unregister":
            {
                var (ok, output) = ScheduledTaskHelper.Unregister();
                Console.WriteLine(output);
                return ok ? 0 : 1;
            }

            case "start":
            {
                Console.WriteLine("[Recorder] Iniciando Caixa-Preta em modo CLI (pressione Ctrl+C para parar)...");
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                ConsoleCancelEventHandler handler = (_, e) =>
                {
                    e.Cancel = true;
                    linkedCts.Cancel();
                };
                Console.CancelKeyPress += handler;
                try
                {
                    await services.Recorder.StartAsync(linkedCts.Token);
                    try { await Task.Delay(Timeout.Infinite, linkedCts.Token); } catch (OperationCanceledException) { }
                    await services.Recorder.StopAsync();
                    Console.WriteLine($"[Recorder] Encerrado. Amostras gravadas: {services.Recorder.SamplesRecorded}");
                }
                finally
                {
                    Console.CancelKeyPress -= handler;
                }
                return 0;
            }

            case "stop":
                Console.WriteLine("[Recorder] Se houver instancia em segundo plano na bandeja, encerre-a pelo icone da bandeja ou feche a tarefa.");
                return 0;

            default:
                return 2;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            CrashDoctor CLI (100% User-Mode / Anti-Cheat Safe)
            Comandos:
              CrashDoctor.exe                              Abre a interface grafica (WPF)
              CrashDoctor.exe scan [--export html,json,md] [--out <dir>] [--days <n>] [--pdb-online]
              CrashDoctor.exe import-hwinfo <arquivo.csv>
              CrashDoctor.exe recorder start|stop|status|register|unregister
            """);
    }
}
