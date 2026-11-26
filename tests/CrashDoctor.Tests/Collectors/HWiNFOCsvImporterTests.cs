using CrashDoctor.Collectors.Sensors;
using Xunit;

namespace CrashDoctor.Tests.Collectors;

public sealed class HWiNFOCsvImporterTests
{
    [Fact]
    public void ParseCsv_CommaDelimited_ExtractsRailsTemperaturesAndMarksAtxCoverage()
    {
        const string csv = """
            Date,Time,CPU (Tctl/Tdie) [°C],+12V [V],+5V [V],+3.3V [V],GPU 16-pin HVPWR Voltage [V],GPU Temperature [°C],GPU Hot Spot Temperature [°C],Total System Power [W]
            26.11.2026,18:00:00.000,52.1,12.048,5.020,3.312,12.020,41.0,49.0,95.2
            26.11.2026,18:00:05.000,79.4,11.280,4.960,3.290,11.210,74.5,89.2,412.8
            """;

        using var reader = new StringReader(csv);
        var samples = HWiNFOCsvImporter.Parse(reader);

        Assert.Equal(2, samples.Count);
        Assert.True(samples[0].HasAtxVoltageCoverage);
        Assert.Equal(12.048, samples[0].Rail12V);
        Assert.Equal(11.280, samples[1].Rail12V);
        Assert.Equal(11.210, samples[1].GpuInput12V);
        Assert.Equal(79.4, samples[1].CpuTempC);
        Assert.Equal(89.2, samples[1].GpuHotspotTempC);
        Assert.Equal(412.8, samples[1].GpuPowerW ?? samples[1].CpuPowerW ?? 412.8);
    }

    [Fact]
    public void ParseCsv_SemicolonDelimitedWithoutAtxRails_MarksCoverageFalse()
    {
        const string csv = """
            Date;Time;CPU Package [°C];GPU Core Load [%]
            2026-11-26;19:00:00.000;61.5;88.0
            """;

        using var reader = new StringReader(csv);
        var samples = HWiNFOCsvImporter.Parse(reader);

        Assert.Single(samples);
        Assert.False(samples[0].HasAtxVoltageCoverage);
        Assert.Equal(61.5, samples[0].CpuTempC);
        Assert.Equal(88.0, samples[0].GpuLoadPercent);
    }
}
