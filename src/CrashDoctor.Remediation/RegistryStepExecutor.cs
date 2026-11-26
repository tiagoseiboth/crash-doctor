using CrashDoctor.Core.Models;
using Microsoft.Win32;

namespace CrashDoctor.Remediation;

public static class RegistryStepExecutor
{
    public static RegistryBackupEntry ApplyAndBackup(FixStep step)
    {
        if (string.IsNullOrWhiteSpace(step.RegistryHive) ||
            string.IsNullOrWhiteSpace(step.RegistrySubKey) ||
            string.IsNullOrWhiteSpace(step.RegistryValueName))
        {
            throw new InvalidOperationException("FixStep RegistrySet com campos obrigatorios ausentes.");
        }

        var hive = ParseHive(step.RegistryHive);
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.CreateSubKey(step.RegistrySubKey, writable: true)
                        ?? throw new InvalidOperationException($"Nao foi possivel abrir/criar {step.RegistryHive}\\{step.RegistrySubKey}");

        var prevObj = key.GetValue(step.RegistryValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        RegistryBackupEntry backup;
        if (prevObj is null)
        {
            backup = new RegistryBackupEntry(step.RegistryHive, step.RegistrySubKey, step.RegistryValueName, true, null, null);
        }
        else
        {
            var prevKind = key.GetValueKind(step.RegistryValueName);
            backup = new RegistryBackupEntry(
                step.RegistryHive,
                step.RegistrySubKey,
                step.RegistryValueName,
                false,
                prevKind.ToString(),
                Convert.ToString(prevObj, System.Globalization.CultureInfo.InvariantCulture));
        }

        var targetKind = Enum.TryParse<RegistryValueKind>(step.RegistryValueKind, ignoreCase: true, out var parsedKind)
            ? parsedKind
            : RegistryValueKind.DWord;

        object typedValue = targetKind switch
        {
            RegistryValueKind.DWord => Convert.ToInt32(step.RegistryTargetValue, System.Globalization.CultureInfo.InvariantCulture),
            RegistryValueKind.QWord => Convert.ToInt64(step.RegistryTargetValue, System.Globalization.CultureInfo.InvariantCulture),
            _ => step.RegistryTargetValue ?? string.Empty
        };

        key.SetValue(step.RegistryValueName, typedValue, targetKind);
        return backup;
    }

    public static void Restore(RegistryBackupEntry backup)
    {
        var hive = ParseHive(backup.Hive);
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(backup.SubKey, writable: true);
        if (key is null) return;

        if (backup.DidNotExist)
        {
            key.DeleteValue(backup.ValueName, throwOnMissingValue: false);
            return;
        }

        var kind = Enum.TryParse<RegistryValueKind>(backup.PreviousValueKind, ignoreCase: true, out var parsedKind)
            ? parsedKind
            : RegistryValueKind.String;

        object typed = kind switch
        {
            RegistryValueKind.DWord => Convert.ToInt32(backup.PreviousValueSerialized, System.Globalization.CultureInfo.InvariantCulture),
            RegistryValueKind.QWord => Convert.ToInt64(backup.PreviousValueSerialized, System.Globalization.CultureInfo.InvariantCulture),
            _ => backup.PreviousValueSerialized ?? string.Empty
        };

        key.SetValue(backup.ValueName, typed, kind);
    }

    private static RegistryHive ParseHive(string hive) => hive.ToUpperInvariant() switch
    {
        "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
        "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
        _ => throw new NotSupportedException($"Hive de registro nao suportada: {hive}")
    };
}
