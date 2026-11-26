using System.IO.MemoryMappedFiles;
using System.Text;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class HWiNFOSharedMemoryProvider : ISensorProvider
{
    private const string SharedMemName = @"Global\HWiNFO_SENS_SM2";
    private const uint SignatureHWiS = 0x53695748;

    public string ProviderName => "HWiNFO64 Shared Memory";
    public bool IsAvailable { get; private set; }

    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => ReadSync(cancellationToken), cancellationToken);
    }

    private IReadOnlyList<SensorReading> ReadSync(CancellationToken ct)
    {
        var entries = new List<SensorReading>();
        IsAvailable = false;

        try
        {
            using var mmf = MemoryMappedFile.OpenExisting(SharedMemName, MemoryMappedFileRights.Read);
            using var stream = mmf.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);

            var header = new byte[44];
            if (stream.Read(header, 0, header.Length) < 44) return entries;
            if (BitConverter.ToUInt32(header, 0) != SignatureHWiS) return entries;

            var offsetSensors = BitConverter.ToUInt32(header, 20);
            var sizeSensor = BitConverter.ToUInt32(header, 24);
            var numSensors = BitConverter.ToUInt32(header, 28);
            var offsetReadings = BitConverter.ToUInt32(header, 32);
            var sizeReading = BitConverter.ToUInt32(header, 36);
            var numReadings = BitConverter.ToUInt32(header, 40);

            if (sizeSensor < 264 || sizeReading < 316 || numSensors > 2048 || numReadings > 16384)
                return entries;

            var sensorNames = new string[numSensors];
            var sensorBuf = new byte[sizeSensor];
            for (uint i = 0; i < numSensors; i++)
            {
                ct.ThrowIfCancellationRequested();
                var pos = (long)offsetSensors + ((long)i * sizeSensor);
                stream.Seek(pos, SeekOrigin.Begin);
                if (stream.Read(sensorBuf, 0, (int)sizeSensor) < 264) break;
                var userName = ReadLatin1Z(sensorBuf, 136, 128);
                var origName = ReadLatin1Z(sensorBuf, 8, 128);
                sensorNames[i] = !string.IsNullOrEmpty(userName) ? userName : origName;
            }

            var readingBuf = new byte[sizeReading];
            for (uint i = 0; i < numReadings; i++)
            {
                ct.ThrowIfCancellationRequested();
                var pos = (long)offsetReadings + ((long)i * sizeReading);
                stream.Seek(pos, SeekOrigin.Begin);
                if (stream.Read(readingBuf, 0, (int)sizeReading) < 316) break;

                var rType = BitConverter.ToInt32(readingBuf, 0);
                var sensorIdx = BitConverter.ToUInt32(readingBuf, 4);
                var labelOrig = ReadLatin1Z(readingBuf, 12, 128);
                var labelUser = ReadLatin1Z(readingBuf, 140, 128);
                var unit = ReadLatin1Z(readingBuf, 268, 16);
                var val = BitConverter.ToDouble(readingBuf, 284);

                if (double.IsNaN(val) || double.IsInfinity(val)) continue;

                var hw = sensorIdx < numSensors && !string.IsNullOrEmpty(sensorNames[sensorIdx])
                    ? sensorNames[sensorIdx]
                    : "Sistema";

                entries.Add(new SensorReading(
                    ProviderName,
                    hw,
                    !string.IsNullOrEmpty(labelUser) ? labelUser : labelOrig,
                    MapCategory(rType, unit),
                    val,
                    unit));
            }

            IsAvailable = entries.Count > 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IsAvailable = false;
        }

        return entries;
    }

    private static string ReadLatin1Z(byte[] buf, int offset, int maxLen)
    {
        var len = 0;
        while (len < maxLen && (offset + len) < buf.Length && buf[offset + len] != 0)
            len++;
        return len == 0 ? string.Empty : Encoding.Latin1.GetString(buf, offset, len).Trim();
    }

    private static SensorCategory MapCategory(int tReading, string unit) => tReading switch
    {
        1 => SensorCategory.Temperature,
        2 => SensorCategory.Voltage,
        3 => SensorCategory.Fan,
        5 => SensorCategory.Power,
        6 => SensorCategory.Clock,
        7 => SensorCategory.Load,
        _ when unit.Contains("°C", StringComparison.OrdinalIgnoreCase) || unit == "C" => SensorCategory.Temperature,
        _ when unit == "V" || unit == "mV" => SensorCategory.Voltage,
        _ when unit == "W" => SensorCategory.Power,
        _ when unit == "%" => SensorCategory.Load,
        _ when unit.Contains("MHz", StringComparison.OrdinalIgnoreCase) => SensorCategory.Clock,
        _ when unit.Contains("RPM", StringComparison.OrdinalIgnoreCase) => SensorCategory.Fan,
        _ => SensorCategory.Other
    };
}
