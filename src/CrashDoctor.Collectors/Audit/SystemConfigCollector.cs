using System.Diagnostics;
using System.Management;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;
using CrashDoctor.Core.Security;
using Microsoft.Win32;

namespace CrashDoctor.Collectors.Audit;

public sealed record SystemAuditPayload(
    HardwareSummary Hardware,
    IReadOnlyList<ConfigAuditItem> ConfigAudit,
    IReadOnlyList<CrashEvent> AuditEvents);

public sealed class SystemConfigCollector : ICollector<SystemAuditPayload>
{
    public string Name => "Auditoria de Configuracoes & Hardware";

    public Task<CollectorResult<SystemAuditPayload>> CollectAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        return Task.Run(() => CollectSync(sw, cancellationToken), cancellationToken);
    }

    private CollectorResult<SystemAuditPayload> CollectSync(Stopwatch sw, CancellationToken ct)
    {
        var items = new List<ConfigAuditItem>();
        var auditEvents = new List<CrashEvent>();
        var notes = new List<string>();

        AuditRegistrySettings(items);
        AuditPowerAspm(items, notes);

        var osVer = QuerySingleWmi(@"root\CIMV2", "SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem",
            mo => $"{mo["Caption"]} ({mo["Version"]})", notes) ?? Environment.OSVersion.ToString();
        var biosVer = QuerySingleWmi(@"root\CIMV2", "SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS",
            mo => $"{mo["Manufacturer"]} {mo["SMBIOSBIOSVersion"]}", notes) ?? "Desconhecida";
        var cpuName = QuerySingleWmi(@"root\CIMV2", "SELECT Name FROM Win32_Processor",
            mo => mo["Name"]?.ToString()?.Trim() ?? "CPU", notes) ?? "CPU Desconhecida";

        var ramSummary = AuditMemoryModules(items, notes);
        var gpus = QueryGpus(notes);
        var storage = QueryStorageHealth(items, notes);
        var hvciEnabled = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") == 1;
        var isSafeMode = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SafeBoot\Option", "OptionValue") is > 0;

        AuditFlaggedDriversAndPnp(items, auditEvents, notes, ct);

        var hw = new HardwareSummary(osVer, biosVer, cpuName, ramSummary, isSafeMode, hvciEnabled, gpus, storage);
        var availability = notes.Count == 0 ? CollectorAvailability.Ok : CollectorAvailability.Partial;

        return new CollectorResult<SystemAuditPayload>(
            Name,
            availability,
            new SystemAuditPayload(hw, items, auditEvents),
            notes.Count > 0 ? string.Join(" | ", notes) : null,
            sw.Elapsed);
    }

    private static void AuditRegistrySettings(List<ConfigAuditItem> items)
    {
        var mpo = ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
        items.Add(new ConfigAuditItem(
            "mpo_status",
            "MPO (Multi-Plane Overlay)",
            mpo == 5 ? "Desativado (OverlayTestMode=5)" : "Ativado (padrao)",
            "Desativado se houver TDR/cintilacao",
            mpo == 5 ? ConfigRiskLevel.Healthy : ConfigRiskLevel.Advisory,
            "MPO pode causar travamentos de driver de video (TDR 4101) e telas pretas em GPUs AMD/NVIDIA.",
            mpo == 5 ? null : "disable-mpo"));

        var tdrDelay = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "TdrDelay");
        items.Add(new ConfigAuditItem(
            "tdr_delay",
            "GPU TdrDelay",
            tdrDelay.HasValue ? $"{tdrDelay.Value}s" : "2s (padrao)",
            "8s–10s em sistemas com picos de carga",
            (tdrDelay ?? 2) >= 8 ? ConfigRiskLevel.Healthy : ConfigRiskLevel.Advisory,
            "Aumentar o TdrDelay evita resets falsos de driver durante compilacao de shaders ou transientes.",
            (tdrDelay ?? 2) >= 8 ? null : "set-tdr-delay"));

        var fastStartup = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled");
        items.Add(new ConfigAuditItem(
            "fast_startup",
            "Inicializacao Rapida (Fast Startup)",
            fastStartup == 0 ? "Desativada" : "Ativada",
            "Desativada para diagnostico limpo",
            fastStartup == 0 ? ConfigRiskLevel.Healthy : ConfigRiskLevel.Advisory,
            "Fast Startup preserva estado parcial do kernel entre reinicios e pode perpetuar falhas de driver.",
            fastStartup == 0 ? null : "disable-fast-startup"));

        var dumpType = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled");
        var pagefile = ReadMultiString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles");
        var dumpOk = dumpType is > 0 && pagefile.Length > 0;
        items.Add(new ConfigAuditItem(
            "crash_dump_config",
            "Minidumps & Pagefile",
            $"CrashDumpEnabled={dumpType?.ToString() ?? "N/D"}, Pagefile={(pagefile.Length > 0 ? "Ativo" : "Desativado")}",
            "Small Memory Dump (3) + Pagefile ativo",
            dumpOk ? ConfigRiskLevel.Healthy : ConfigRiskLevel.Risk,
            "Sem Pagefile e CrashDumpEnabled > 0, o Windows nao grava arquivos .dmp apos uma Tela Azul.",
            dumpOk ? null : "enable-small-minidump"));

        var hags = ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
        items.Add(new ConfigAuditItem(
            "hags_status",
            "Agendamento de GPU (HAGS)",
            hags == 2 ? "Ativado (2)" : hags == 1 ? "Desativado (1)" : "Padrao do sistema",
            "Desativar caso ocorram crashes DX12",
            ConfigRiskLevel.Healthy,
            "HAGS pode influenciar estabilidade em certos drivers DX12.",
            "toggle-hags"));

        var ulps = FindRegistryDwordInClass(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", "EnableUlps");
        if (ulps.HasValue)
        {
            items.Add(new ConfigAuditItem(
                "amd_ulps",
                "AMD ULPS (Ultra Low Power State)",
                ulps.Value == 0 ? "Desativado (0)" : "Ativado (1)",
                "Desativado (0)",
                ulps.Value == 0 ? ConfigRiskLevel.Healthy : ConfigRiskLevel.Advisory,
                "ULPS em GPUs AMD pode causar congelamentos em transicao idle/carga.",
                ulps.Value == 0 ? null : "disable-ulps-amd"));
        }
    }

    private static void AuditPowerAspm(List<ConfigAuditItem> items, List<string> notes)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powercfg.exe",
                Arguments = "/q SCHEME_CURRENT SUB_PCIEXPRESS ASPM",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);
            var isOff = output.Contains("0x00000000", StringComparison.OrdinalIgnoreCase);
            items.Add(new ConfigAuditItem(
                "pcie_aspm",
                "PCIe Link State Power Management (ASPM)",
                isOff ? "Desligado (0x0)" : "Economia de energia ativa",
                "Desligado em desktops",
                isOff ? ConfigRiskLevel.Healthy : ConfigRiskLevel.Advisory,
                "ASPM agressivo pode gerar erros WHEA 17 (PCIe) e resets de GPU/NVMe.",
                isOff ? null : "disable-pcie-aspm"));
        }
        catch (Exception ex)
        {
            notes.Add($"powercfg indisponivel: {ex.Message}");
        }
    }

    private static string AuditMemoryModules(List<ConfigAuditItem> items, List<string> notes)
    {
        var speeds = new List<uint>();
        var manufacturers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        int sticks = 0;

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT Capacity, ConfiguredClockSpeed, Speed, Manufacturer FROM Win32_PhysicalMemory");
            foreach (ManagementObject mo in searcher.Get())
            {
                sticks++;
                if (long.TryParse(mo["Capacity"]?.ToString(), out var cap)) totalBytes += cap;
                var spd = Convert.ToUInt32(mo["ConfiguredClockSpeed"] ?? mo["Speed"] ?? 0);
                if (spd > 0) speeds.Add(spd);
                var mfg = mo["Manufacturer"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(mfg)) manufacturers.Add(mfg);
            }
        }
        catch (Exception ex)
        {
            notes.Add($"WMI Memoria falhou: {ex.Message}");
            return "RAM N/D";
        }

        if (manufacturers.Count > 1 || speeds.Distinct().Count() > 1)
        {
            items.Add(new ConfigAuditItem(
                "ram_mixed_modules",
                "Modulos de RAM Mistos",
                $"{sticks} pentes ({string.Join(", ", manufacturers)}; {string.Join("/", speeds.Distinct())} MT/s)",
                "Modulos identicos / JEDEC se houver BSOD",
                ConfigRiskLevel.Advisory,
                "Misturar fabricantes ou frequencias diferentes eleva instabilidade com XMP/EXPO ativo."));
        }

        var gb = totalBytes / (1024.0 * 1024.0 * 1024.0);
        var avgSpeed = speeds.Count > 0 ? speeds.Max() : 0;
        return $"{gb:F0} GB ({sticks}x, {avgSpeed} MT/s)";
    }

    private static IReadOnlyList<GpuAdapterInfo> QueryGpus(List<string> notes)
    {
        var gpus = new List<GpuAdapterInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT Name, AdapterCompatibility, DriverVersion, PNPDeviceID FROM Win32_VideoController");
            foreach (ManagementObject mo in searcher.Get())
            {
                var name = mo["Name"]?.ToString()?.Trim() ?? "GPU";
                var vendor = mo["AdapterCompatibility"]?.ToString()?.Trim() ?? "Unknown";
                var drv = mo["DriverVersion"]?.ToString()?.Trim() ?? "";
                var pnp = mo["PNPDeviceID"]?.ToString()?.Trim() ?? "";
                var isDiscrete = name.Contains("RTX", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("GTX", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("RX ", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Arc ", StringComparison.OrdinalIgnoreCase);
                gpus.Add(new GpuAdapterInfo(name, vendor, drv, pnp, isDiscrete));
            }
        }
        catch (Exception ex)
        {
            notes.Add($"WMI GPU falhou: {ex.Message}");
        }
        return gpus;
    }

    private static IReadOnlyList<StorageHealthInfo> QueryStorageHealth(List<ConfigAuditItem> items, List<string> notes)
    {
        var list = new List<StorageHealthInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"ROOT\Microsoft\Windows\Storage",
                "SELECT DeviceId, Temperature, Wear, ReadErrorsUncorrected, WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter");
            foreach (ManagementObject mo in searcher.Get())
            {
                var id = mo["DeviceId"]?.ToString() ?? "Disco";
                double? temp = mo["Temperature"] is not null ? Convert.ToDouble(mo["Temperature"]) : null;
                int? wear = mo["Wear"] is not null ? Convert.ToInt32(mo["Wear"]) : null;
                int? readErr = mo["ReadErrorsUncorrected"] is not null ? Convert.ToInt32(mo["ReadErrorsUncorrected"]) : null;
                int? writeErr = mo["WriteErrorsUncorrected"] is not null ? Convert.ToInt32(mo["WriteErrorsUncorrected"]) : null;

                list.Add(new StorageHealthInfo(id, temp, wear, readErr, writeErr));

                if ((readErr ?? 0) > 0 || (writeErr ?? 0) > 0)
                {
                    items.Add(new ConfigAuditItem(
                        "storage_smart_errors",
                        $"Erros SMART em Disco {id}",
                        $"Leitura={readErr ?? 0}, Escrita={writeErr ?? 0}",
                        "0 erros nao corrigidos",
                        ConfigRiskLevel.Risk,
                        "Erros fisicos nao corrigidos de leitura/escrita indicam risco de degradacao do SSD/NVMe."));
                }
            }
        }
        catch (Exception ex)
        {
            notes.Add($"SMART Storage WMI indisponivel: {ex.Message}");
        }
        return list;
    }

    private static void AuditFlaggedDriversAndPnp(
        List<ConfigAuditItem> items,
        List<CrashEvent> auditEvents,
        List<string> notes,
        CancellationToken ct)
    {
        try
        {
            using var drvSearcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT Name, State, PathName FROM Win32_SystemDriver WHERE State='Running'");
            foreach (ManagementObject mo in drvSearcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                var name = mo["Name"]?.ToString() ?? "";
                if (AntiCheatGuard.IsFlaggedKernelDriver(name))
                {
                    items.Add(new ConfigAuditItem(
                        "anticheat_flagged_driver",
                        $"Driver bloqueado por Anti-Cheat ativo ({name})",
                        "Em execucao (Kernel)",
                        "Desativar antes de jogar FACEIT/Vanguard",
                        ConfigRiskLevel.Risk,
                        $"O driver '{name}' costuma ser bloqueado por FACEIT Anti-Cheat ou Riot Vanguard."));

                    auditEvents.Add(new CrashEvent(
                        $"Audit:Driver:{name}",
                        DateTimeOffset.UtcNow,
                        CrashEventSource.SystemConfig,
                        "AntiCheatAudit",
                        0,
                        EventSeverity.Warning,
                        $"Driver de kernel sensivel a anti-cheat detectado: {name}",
                        ModuleOrDriver: name));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notes.Add($"Auditoria de drivers WMI falhou: {ex.Message}");
        }
    }

    private static string? QuerySingleWmi(string scope, string query, Func<ManagementObject, string> selector, List<string> notes)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            foreach (ManagementObject mo in searcher.Get())
                return selector(mo);
        }
        catch (Exception ex)
        {
            notes.Add($"WMI ({query}) falhou: {ex.Message}");
        }
        return null;
    }

    private static int? ReadDword(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey);
            var val = key?.GetValue(valueName);
            return val is null ? null : Convert.ToInt32(val);
        }
        catch
        {
            return null;
        }
    }

    private static string[] ReadMultiString(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(valueName) as string[] ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static int? FindRegistryDwordInClass(string classSubKey, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var classKey = baseKey.OpenSubKey(classSubKey);
            if (classKey is null) return null;
            foreach (var childName in classKey.GetSubKeyNames())
            {
                if (!childName.All(char.IsDigit)) continue;
                using var child = classKey.OpenSubKey(childName);
                var val = child?.GetValue(valueName);
                if (val is not null) return Convert.ToInt32(val);
            }
        }
        catch { }
        return null;
    }
}
