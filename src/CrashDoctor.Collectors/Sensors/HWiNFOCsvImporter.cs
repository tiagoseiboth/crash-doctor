using System.Globalization;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public static class HWiNFOCsvImporter
{
    private static readonly string[] DateFormats =
    [
        "dd.MM.yyyy HH:mm:ss.fff",
        "dd.MM.yyyy HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.fff",
        "yyyy-MM-dd HH:mm:ss",
        "MM/dd/yyyy HH:mm:ss.fff",
        "MM/dd/yyyy HH:mm:ss"
    ];

    public static IReadOnlyList<TelemetrySample> ImportFile(string csvPath)
    {
        using var reader = new StreamReader(csvPath);
        return Parse(reader);
    }

    public static IReadOnlyList<TelemetrySample> Parse(TextReader reader)
    {
        var headerLine = reader.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine)) return [];

        var delimiter = DetectDelimiter(headerLine);
        var headers = SplitCsvLine(headerLine, delimiter);
        var samples = new List<TelemetrySample>();

        var idxDate = FindColumn(headers, "Date");
        var idxTime = FindColumn(headers, "Time");
        var idxCpuTemp = FindColumnAny(headers, "CPU (Tctl/Tdie)", "CPU Package", "Core Max", "CPU Temperature");
        var idxCpuPower = FindColumnAny(headers, "CPU Package Power", "CPU PPT", "Potência total da CPU");
        var idxCpuLoad = FindColumnAny(headers, "Total CPU Usage", "Uso total da CPU", "CPU Usage");
        var idxGpuEdge = FindColumnAny(headers, "GPU Temperature", "Temperatura GPU", "GPU Core Temperature");
        var idxGpuHotspot = FindColumnAny(headers, "GPU Hot Spot", "GPU Hotspot", "ponto quente");
        var idxGpuPower = FindColumnAny(headers, "Total Board Power", "Total Graphics Power", "GPU Power", "GPU Chip Power", "Total System Power");
        var idxGpuLoad = FindColumnAny(headers, "GPU Utilization", "GPU Core Load", "Utilização de GPU");
        var idxVrmTemp = FindColumnAny(headers, "VRM", "VR MOS", "VR VOUT", "GPU VR VDDC");
        var idx12V = FindExactRailColumn(headers, "+12V", "SOC");
        if (idx12V < 0) idx12V = FindExactRailColumn(headers, "+12V");
        var idx5V = FindExactRailColumn(headers, "+5V", "SB");
        var idx3V3 = FindExactRailColumn(headers, "+3.3V", "+3.3VSB");
        if (idx3V3 < 0) idx3V3 = FindColumnAny(headers, "3VCC", "AVCC3", "3VSB");
        var idxGpu12V = FindColumnAny(headers, "16-pin HVPWR Voltage", "12VHPWR", "PCIe +12V", "+12V SOC Input", "8-pin");

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = SplitCsvLine(line, delimiter);
            if (cols.Length < 2 || cols[0].Equals("Date", StringComparison.OrdinalIgnoreCase)) continue;

            var ts = ParseTimestamp(cols, idxDate, idxTime);
            var r12 = ReadDouble(cols, idx12V);
            var r5 = ReadDouble(cols, idx5V);
            var r33 = ReadDouble(cols, idx3V3);
            var g12 = ReadDouble(cols, idxGpu12V);

            samples.Add(new TelemetrySample(
                TimestampUtc: ts,
                CpuTempC: ReadDouble(cols, idxCpuTemp),
                CpuPowerW: ReadDouble(cols, idxCpuPower),
                CpuLoadPercent: ReadDouble(cols, idxCpuLoad),
                GpuEdgeTempC: ReadDouble(cols, idxGpuEdge),
                GpuHotspotTempC: ReadDouble(cols, idxGpuHotspot),
                GpuPowerW: ReadDouble(cols, idxGpuPower),
                GpuLoadPercent: ReadDouble(cols, idxGpuLoad),
                VrmTempC: ReadDouble(cols, idxVrmTemp),
                Rail12V: r12,
                Rail5V: r5,
                Rail3V3: r33,
                GpuInput12V: g12,
                HasAtxVoltageCoverage: r12.HasValue || r5.HasValue || r33.HasValue,
                RawReadings: []));
        }

        return samples;
    }

    private static char DetectDelimiter(string headerLine)
    {
        var commas = headerLine.Count(c => c == ',');
        var semis = headerLine.Count(c => c == ';');
        return semis > commas ? ';' : ',';
    }

    private static string[] SplitCsvLine(string line, char delimiter)
    {
        var parts = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;

        foreach (var ch in line)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (ch == delimiter && !inQuotes)
            {
                parts.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }
        parts.Add(current.ToString().Trim());
        return [.. parts];
    }

    private static int FindColumn(string[] headers, string exactPrefix)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            if (headers[i].Equals(exactPrefix, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private static int FindColumnAny(string[] headers, params string[] substrings)
    {
        foreach (var sub in substrings)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                if (headers[i].Contains(sub, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }
        return -1;
    }

    private static int FindExactRailColumn(string[] headers, string railToken, string? excludeToken = null)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            if (headers[i].Contains(railToken, StringComparison.OrdinalIgnoreCase) &&
                (excludeToken is null || !headers[i].Contains(excludeToken, StringComparison.OrdinalIgnoreCase)))
                return i;
        }
        return -1;
    }

    private static DateTimeOffset ParseTimestamp(string[] cols, int idxDate, int idxTime)
    {
        var d = idxDate >= 0 && idxDate < cols.Length ? cols[idxDate] : "";
        var t = idxTime >= 0 && idxTime < cols.Length ? cols[idxTime] : "";
        var combined = $"{d} {t}".Trim();

        if (DateTimeOffset.TryParseExact(combined, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
            return dt.ToUniversalTime();
        if (DateTimeOffset.TryParse(combined, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
            return dt.ToUniversalTime();

        return DateTimeOffset.UtcNow;
    }

    private static double? ReadDouble(string[] cols, int index)
    {
        if (index < 0 || index >= cols.Length) return null;
        var raw = cols[index].Replace(',', '.');
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
}
