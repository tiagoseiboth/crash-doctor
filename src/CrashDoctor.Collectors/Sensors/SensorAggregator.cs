using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class SensorAggregator(IEnumerable<ISensorProvider> providers)
{
    private readonly IReadOnlyList<ISensorProvider> _providers = providers.ToList();
    private List<string> _lastStatuses = [];

    public static SensorAggregator CreateDefault() => new(
    [
        new HWiNFOSharedMemoryProvider(),
        new NvidiaNvmlProvider(),
        new AmdAdlProvider(),
        new WindowsWmiSensorProvider()
    ]);

    public string GetStatusSummary()
        => _lastStatuses.Count == 0 ? "Nenhuma leitura realizada ainda." : string.Join(" | ", _lastStatuses);

    public async Task<TelemetrySample> SampleAsync(CancellationToken cancellationToken)
    {
        var tasks = _providers.Select(async p =>
        {
            var timeout = p is WindowsWmiSensorProvider ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(2);
            using var providerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            providerCts.CancelAfter(timeout);

            try
            {
                var readings = await p.ReadAsync(providerCts.Token);
                var note = p is HWiNFOSharedMemoryProvider hw && !string.IsNullOrWhiteSpace(hw.LastError)
                    ? $"{p.ProviderName}: {hw.LastError}"
                    : $"{p.ProviderName}: {(readings.Count > 0 ? $"OK ({readings.Count})" : "Inativo")}";
                return (Readings: readings, Note: note);
            }
            catch (Exception ex)
            {
                return (Readings: (IReadOnlyList<SensorReading>)[], Note: $"{p.ProviderName}: Erro ({ex.Message})");
            }
        });

        var allBatches = await Task.WhenAll(tasks);
        _lastStatuses = allBatches.Select(b => b.Note).ToList();
        var raw = allBatches.SelectMany(b => b.Readings).ToList();

        var cpuTemp = FindMaxByName(raw, SensorCategory.Temperature, "CPU (Tctl/Tdie)", "Tctl", "CPU Package", "CPU Die", "Core Max", "ACPI Thermal");
        var cpuPower = FindMaxByName(raw, SensorCategory.Power, "CPU Package Power", "CPU Package", "CPU PPT", "Potência total da CPU");
        var cpuLoad = FindMaxByName(raw, SensorCategory.Load, "Total CPU Usage", "Uso total da CPU", "CPU Load");

        var gpuEdge = FindMaxByName(raw, SensorCategory.Temperature, "GPU Core (Edge)", "GPU Temperature", "Temperatura GPU", "GPU Core");
        var gpuHotspot = FindMaxByName(raw, SensorCategory.Temperature, "GPU Hot Spot Temperature", "GPU Hotspot", "Hotspot", "Hot Spot", "ponto quente");
        var gpuPower = FindMaxByName(raw, SensorCategory.Power, "Total Board Power", "Total Graphics Power", "GPU Power", "Potência total da placa", "Potência GPU");
        var gpuLoad = FindMaxByName(raw, SensorCategory.Load, "GPU Utilization", "GPU Core Load", "GPU Load", "Utilização de GPU");
        var vrmTemp = FindMaxByName(raw, SensorCategory.Temperature, "VRM", "VR MOS", "VR VOUT", "GPU VR VDDC", "GPU VR SoC");

        var rail12 = FindVoltageInRange(raw, "+12V", 9.0, 15.0, "SOC", "GPU", "12VHPWR", "HVPWR", "PCIe", "8-pin")
                     ?? FindVoltageInRange(raw, "+12V", 9.0, 15.0);
        var rail5 = FindVoltageInRange(raw, "+5V", 3.5, 6.5, "SB")
                    ?? FindVoltageInRange(raw, "+5V", 3.5, 6.5);
        var rail33 = FindVoltageInRange(raw, "+3.3V", 2.5, 4.2, "SB")
                     ?? FindFirstVoltageInRange(raw, 2.5, 4.2, "3VCC", "AVCC3", "3.3V", "3VSB");
        var gpu12v = FindFirstVoltageInRange(raw, 9.0, 15.0, "12VHPWR", "16-pin HVPWR", "PCIe +12V", "+12V SOC Input", "GPU 12V", "8-pin");

        return new TelemetrySample(
            TimestampUtc: DateTimeOffset.UtcNow,
            CpuTempC: cpuTemp,
            CpuPowerW: cpuPower,
            CpuLoadPercent: cpuLoad,
            GpuEdgeTempC: gpuEdge,
            GpuHotspotTempC: gpuHotspot,
            GpuPowerW: gpuPower,
            GpuLoadPercent: gpuLoad,
            VrmTempC: vrmTemp,
            Rail12V: rail12,
            Rail5V: rail5,
            Rail3V3: rail33,
            GpuInput12V: gpu12v,
            HasAtxVoltageCoverage: rail12.HasValue || rail5.HasValue || rail33.HasValue,
            RawReadings: raw);
    }

    private static double? FindMaxByName(List<SensorReading> raw, SensorCategory cat, params string[] terms)
    {
        foreach (var term in terms)
        {
            var matches = raw
                .Where(r => r.Category == cat && r.SensorName.Contains(term, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.Value)
                .ToList();
            if (matches.Count > 0) return matches.Max();
        }
        return null;
    }

    private static double? FindVoltageInRange(List<SensorReading> raw, string term, double minValid, double maxValid, params string[] excludes)
    {
        var match = raw.FirstOrDefault(r =>
            r.Category == SensorCategory.Voltage &&
            r.Value >= minValid && r.Value <= maxValid &&
            r.SensorName.Contains(term, StringComparison.OrdinalIgnoreCase) &&
            !excludes.Any(ex => r.SensorName.Contains(ex, StringComparison.OrdinalIgnoreCase)));
        return match?.Value;
    }

    private static double? FindFirstVoltageInRange(List<SensorReading> raw, double minValid, double maxValid, params string[] terms)
    {
        foreach (var term in terms)
        {
            var val = FindVoltageInRange(raw, term, minValid, maxValid);
            if (val.HasValue) return val;
        }
        return null;
    }
}
