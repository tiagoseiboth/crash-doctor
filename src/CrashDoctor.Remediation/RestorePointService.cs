using System.Management;

namespace CrashDoctor.Remediation;

public interface IRestorePointService
{
    Task<(bool Created, string Note)> TryCreateRestorePointAsync(string description, CancellationToken cancellationToken);
}

public sealed class WindowsRestorePointService : IRestorePointService
{
    public Task<(bool Created, string Note)> TryCreateRestorePointAsync(string description, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            try
            {
                using var srClass = new ManagementClass(@"\\.\ROOT\DEFAULT:SystemRestore");
                using var inParams = srClass.GetMethodParameters("CreateRestorePoint");
                inParams["Description"] = description;
                inParams["RestorePointType"] = 12; // MODIFY_SETTINGS
                inParams["EventType"] = 100;       // BEGIN_SYSTEM_CHANGE

                using var outParams = srClass.InvokeMethod("CreateRestorePoint", inParams, null);
                var ret = Convert.ToUInt32(outParams?["ReturnValue"] ?? 1u);
                if (ret == 0)
                    return (true, "Ponto de Restauracao criado com sucesso.");

                return (false, $"Windows nao criou novo Ponto de Restauracao (codigo {ret} — pode ser o limite de 24h entre pontos). Snapshot JSON garantido.");
            }
            catch (Exception ex)
            {
                return (false, $"Aviso ao criar Ponto de Restauracao ({ex.Message}). Snapshot JSON garantido.");
            }
        }, cancellationToken);
    }
}
