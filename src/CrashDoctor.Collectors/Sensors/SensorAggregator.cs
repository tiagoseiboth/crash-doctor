using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class SensorAggregator(IEnumerable<ISensorProvider> providers)
{
    private readonly IReadOnlyList<ISensorProvider> _providers = providers.ToList();

    public static SensorAggregator CreateDefault() => new(
    [
        new HWiNFOSharedMemoryProvider(),
        new NvidiaNvmlProvider(),
        new AmdAdlProvider(),
        new WindowsWmiSensorProvider()
    ]);

    public async Task<TelemetrySample> SampleAsync(CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

        var tasks = _providers.Select(async p =>
        {
            try
            {
                return await p.ReadAsync(timeoutCts.Token);
            }
            catch
            {
                return (IReadOnlyList<SensorReading>)[];
            }
        });

        var allBatches = await Task.WhenAll(tasks);
        var raw = allBatches.SelectMany(b => b).ToList();

        var cpuTemp = FindMaxByName(raw, SensorCategory.Temperature, "Tctl", "CPU Package", "Core Max", "ACPI Thermal");
        var cpuPower = FindMaxByName(raw, SensorCategory.Power, "CPU Package", "CPU PPT");
        var cpuLoad = FindMaxByName(raw, SensorCategory.Load, "Total CPU", "CPU Load");

        var gpuEdge = FindMaxByName(raw, SensorCategory.Temperature, "GPU Core (Edge)", "GPU Temperature", "GPU Core");
        var gpuHotspot = FindMaxByName(raw, SensorCategory.Temperature, "Hotspot", "Hot Spot");
        var gpuPower = FindMaxByName(raw, SensorCategory.Power, "GPU Power", "Potência GPU");
        var gpuLoad = FindMaxByName(raw, SensorCategory.Load, "GPU Load", "GPU Core Load");
        var vrmTemp = FindMaxByName(raw, SensorCategory.Temperature, "VRM", "VR MOS", "VR VOUT");

        var rail12 = FindFirstVoltage(raw, "+12V");
        var rail5 = FindFirstVoltage(raw, "+5V");
        var rail33 = FindFirstVoltage(raw, "+3.3V", "+3.3VSB");
        var gpu12v = FindFirstVoltage(raw, "12VHPWR", "16-pin HVPWR", "PCIe +12V");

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

    private static double? FindFirstVoltage(List<SensorReading> raw, string term, string? exclude = null)
    {
        var match = raw.FirstOrDefault(r =>
            r.Category == SensorCategory.Voltage &&
            r.SensorName.Contains(term, StringComparison.OrdinalIgnoreCase) &&
            (exclude is null || !r.SensorName.Contains(exclude, StringComparison.OrdinalIgnoreCase)));
        return match?.Value;
    }

    private static double? FindFirstVoltage(List<SensorReading> raw, params string[] terms)
    {
        foreach (var term in terms)
        {
            var val = FindFirstVoltage(raw, term, null);
            if (val.HasValue) return val;
        }
        return null;
    }
}
