using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Remediation;

public sealed class RemediationManager(
    string rollbackDirectory,
    IRestorePointService? restorePointService = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IRestorePointService _restorePointService = restorePointService ?? new WindowsRestorePointService();

    public static IReadOnlyList<FixAction> LoadCatalog(string catalogPath)
    {
        if (!File.Exists(catalogPath)) return [];
        var json = File.ReadAllText(catalogPath);
        return JsonSerializer.Deserialize<List<FixAction>>(json, JsonOptions) ?? [];
    }

    public static string BuildPreview(FixAction fix)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[{fix.Title}] (Impacto: {fix.RiskLevel}, Reinicio: {(fix.RequiresReboot ? "Sim" : "Nao")})");
        sb.AppendLine($"Motivo: {fix.Rationale}");
        sb.AppendLine();

        int i = 1;
        foreach (var step in fix.Steps)
        {
            sb.AppendLine($"Passo {i++}: {step.Description}");
            switch (step.Kind)
            {
                case FixStepKind.RegistrySet:
                    sb.AppendLine($"  REG: {step.RegistryHive}\\{step.RegistrySubKey} -> {step.RegistryValueName} = {step.RegistryTargetValue} ({step.RegistryValueKind})");
                    break;
                case FixStepKind.PowerShellCommand:
                    sb.AppendLine($"  PS1: {step.PowerShellApply}");
                    break;
                case FixStepKind.GuidanceOnly:
                    sb.AppendLine("  ORIENTACAO MANUAL (nao altera o sistema automaticamente).");
                    break;
            }
        }

        return sb.ToString().TrimEnd();
    }

    public async Task<FixExecutionResult> ApplyAsync(
        FixAction fix,
        bool createRestorePoint,
        CancellationToken cancellationToken,
        bool dryRun = false)
    {
        if (fix.GuidanceOnly)
            return new FixExecutionResult(fix.Id, true, null, "Item apenas de orientacao manual; nenhuma alteracao aplicada.");

        Directory.CreateDirectory(rollbackDirectory);
        var log = new StringBuilder();
        var regBackups = new List<RegistryBackupEntry>();
        var psRollbacks = new List<string>();

        bool rpCreated = false;
        string? rpNote = null;
        if (createRestorePoint && !dryRun)
        {
            (rpCreated, rpNote) = await _restorePointService.TryCreateRestorePointAsync($"CrashDoctor: {fix.Title}", cancellationToken);
            log.AppendLine(rpNote);
        }

        try
        {
            foreach (var step in fix.Steps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (step.Kind == FixStepKind.RegistrySet)
                {
                    if (!dryRun)
                    {
                        var backup = RegistryStepExecutor.ApplyAndBackup(step);
                        regBackups.Add(backup);
                    }
                    log.AppendLine($"[OK] Registro atualizado: {step.RegistryHive}\\{step.RegistrySubKey}\\{step.RegistryValueName} = {step.RegistryTargetValue}");
                }
                else if (step.Kind == FixStepKind.PowerShellCommand && !string.IsNullOrWhiteSpace(step.PowerShellApply))
                {
                    var (code, output) = await PowerShellStepExecutor.ExecuteAsync(step.PowerShellApply, dryRun, cancellationToken);
                    log.AppendLine($"[PS exit={code}] {output}");
                    if (code != 0)
                        throw new InvalidOperationException($"Comando PowerShell falhou (exit {code}): {output}");
                    if (!string.IsNullOrWhiteSpace(step.PowerShellRollback))
                        psRollbacks.Add(step.PowerShellRollback);
                }
            }

            var snapshotId = $"{DateTimeOffset.UtcNow:yyyyMMdd_HHmmssfff}_{fix.Id}";
            var snapshotPath = Path.Combine(rollbackDirectory, $"{snapshotId}.json");
            var snapshot = new RollbackSnapshot(
                snapshotId,
                fix.Id,
                fix.Title,
                DateTimeOffset.UtcNow,
                rpCreated,
                rpNote,
                regBackups,
                psRollbacks);

            await File.WriteAllTextAsync(snapshotPath, JsonSerializer.Serialize(snapshot, JsonOptions), cancellationToken);
            return new FixExecutionResult(fix.Id, true, snapshotPath, log.ToString().Trim());
        }
        catch (Exception ex)
        {
            foreach (var b in regBackups)
            {
                try { RegistryStepExecutor.Restore(b); } catch { }
            }
            return new FixExecutionResult(fix.Id, false, null, log.ToString().Trim(), ex.Message);
        }
    }

    public IReadOnlyList<(string FilePath, RollbackSnapshot Snapshot)> ListSnapshots()
    {
        if (!Directory.Exists(rollbackDirectory)) return [];
        var list = new List<(string, RollbackSnapshot)>();
        foreach (var file in Directory.EnumerateFiles(rollbackDirectory, "*.json").OrderByDescending(f => f))
        {
            try
            {
                var snap = JsonSerializer.Deserialize<RollbackSnapshot>(File.ReadAllText(file), JsonOptions);
                if (snap is not null) list.Add((file, snap));
            }
            catch { }
        }
        return list;
    }

    public async Task<bool> RollbackAsync(string snapshotPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(snapshotPath)) return false;
        var snap = JsonSerializer.Deserialize<RollbackSnapshot>(await File.ReadAllTextAsync(snapshotPath, cancellationToken), JsonOptions);
        if (snap is null) return false;

        foreach (var reg in snap.RegistryBackups.Reverse())
            RegistryStepExecutor.Restore(reg);

        foreach (var cmd in snap.PowerShellRollbackCommands)
            await PowerShellStepExecutor.ExecuteAsync(cmd, dryRun: false, cancellationToken);

        return true;
    }
}
