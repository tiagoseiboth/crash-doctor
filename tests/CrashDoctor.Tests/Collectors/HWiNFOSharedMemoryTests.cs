using System.Text;
using CrashDoctor.Collectors.Sensors;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;
using Xunit;

namespace CrashDoctor.Tests.Collectors;

public sealed class HWiNFOSharedMemoryTests
{
    [Fact]
    public async Task ParseBufferAndAggregate_LocalizedPortugueseHWiNFO_MapsAllRailsAndTempsAccurately()
    {
        var buffer = BuildSyntheticHWiNFOBuffer();
        var readings = HWiNFOSharedMemoryProvider.ParseBuffer(buffer);

        var aggregator = new SensorAggregator([new StubProvider("HWiNFO64 Shared Memory", readings)]);
        var sample = await aggregator.SampleAsync(CancellationToken.None);

        Assert.True(sample.HasAtxVoltageCoverage);
        Assert.Equal(12.164, sample.Rail12V);
        Assert.Equal(5.069, sample.Rail5V);
        Assert.Equal(3.357, sample.Rail3V3);
        Assert.Equal(12.083, sample.GpuInput12V);
        Assert.Equal(45.625, sample.CpuTempC);
        Assert.Equal(33.26, sample.CpuPowerW);
        Assert.Equal(15.616, sample.CpuLoadPercent);
        Assert.Equal(34.0, sample.GpuEdgeTempC);
        Assert.Equal(36.0, sample.GpuHotspotTempC);
        Assert.Equal(20.595, sample.GpuPowerW);
        Assert.Equal(6.0, sample.GpuLoadPercent);
        Assert.Equal(32.154, sample.VrmTempC);
    }

    private sealed class StubProvider(string name, IReadOnlyList<SensorReading> readings) : ISensorProvider
    {
        public string ProviderName => name;
        public bool IsAvailable => true;
        public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(readings);
    }

    private static byte[] BuildSyntheticHWiNFOBuffer()
    {
        const uint szSensor = 392;
        const uint szReading = 460;
        const uint offSensors = 48;

        var sensors = new (string Orig, string User)[]
        {
            ("CPU [#0]: AMD Ryzen 5 5600: Enhanced", "CPU [#0]: AMD Ryzen 5 5600: Enhanced"),
            ("ASUS PRIME B450M-GAMING/BR (ITE IT8655E)", "ASUS PRIME B450M-GAMING/BR (ITE IT8655E)"),
            ("dGPU [#0]: AMD Radeon RX 9060 XT", "dGPU [#0]: AMD Radeon RX 9060 XT")
        };

        var readings = new (int Type, uint SensorIdx, string Orig, string User, string Unit, double Val)[]
        {
            // GPU +12V SOC antes do +12V da placa-mae para garantir que nao sobrescreve Rail12V!
            (2, 2, "+12V SOC Input Voltage", "+12V SOC Tensão de entrada", "V", 12.083),
            (1, 0, "CPU (Tctl/Tdie)", "CPU (Tctl/Tdie)", "°C", 45.625),
            (5, 0, "CPU Package Power", "Potência total da CPU", "W", 33.260),
            (7, 0, "Total CPU Usage", "Uso total da CPU", "%", 15.616),
            (2, 1, "+12V", "+12V", "V", 12.164),
            (2, 1, "+5V", "+5V", "V", 5.069),
            (2, 1, "AVCC3", "AVCC3", "V", 3.357),
            (1, 2, "GPU Temperature", "Temperatura GPU", "°C", 34.0),
            (1, 2, "GPU Hot Spot Temperature", "Temperatura de ponto quente da GPU", "°C", 36.0),
            (1, 2, "GPU VR VDDC Temperature", "GPU VR VDDC Temperatura", "°C", 32.154),
            (5, 2, "Total Board Power (TBP)", "Potência total da placa (TBP)", "W", 20.595),
            (7, 2, "GPU Utilization", "Utilização de GPU", "%", 6.0)
        };

        uint offReadings = offSensors + (uint)sensors.Length * szSensor;
        var buf = new byte[offReadings + (uint)readings.Length * szReading];

        BitConverter.GetBytes(0x53695748u).CopyTo(buf, 0); // "HWiS"
        BitConverter.GetBytes(2u).CopyTo(buf, 4);
        BitConverter.GetBytes(1u).CopyTo(buf, 8);
        BitConverter.GetBytes(offSensors).CopyTo(buf, 20);
        BitConverter.GetBytes(szSensor).CopyTo(buf, 24);
        BitConverter.GetBytes((uint)sensors.Length).CopyTo(buf, 28);
        BitConverter.GetBytes(offReadings).CopyTo(buf, 32);
        BitConverter.GetBytes(szReading).CopyTo(buf, 36);
        BitConverter.GetBytes((uint)readings.Length).CopyTo(buf, 40);

        for (int i = 0; i < sensors.Length; i++)
        {
            var baseOff = (int)(offSensors + i * szSensor);
            WriteLatin1Z(buf, baseOff + 8, sensors[i].Orig, 128);
            WriteLatin1Z(buf, baseOff + 136, sensors[i].User, 128);
        }

        for (int i = 0; i < readings.Length; i++)
        {
            var baseOff = (int)(offReadings + i * szReading);
            BitConverter.GetBytes(readings[i].Type).CopyTo(buf, baseOff + 0);
            BitConverter.GetBytes(readings[i].SensorIdx).CopyTo(buf, baseOff + 4);
            WriteLatin1Z(buf, baseOff + 12, readings[i].Orig, 128);
            WriteLatin1Z(buf, baseOff + 140, readings[i].User, 128);
            WriteLatin1Z(buf, baseOff + 268, readings[i].Unit, 16);
            BitConverter.GetBytes(readings[i].Val).CopyTo(buf, baseOff + 284);
        }

        return buf;
    }

    private static void WriteLatin1Z(byte[] buf, int offset, string value, int maxLen)
    {
        var bytes = Encoding.Latin1.GetBytes(value);
        Array.Copy(bytes, 0, buf, offset, Math.Min(bytes.Length, maxLen - 1));
    }
}
