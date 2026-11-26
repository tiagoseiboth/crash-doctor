using System.IO.MemoryMappedFiles;
using System.Text;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class HWiNFOSharedMemoryProvider : ISensorProvider
{
    private const string GlobalSharedMemName = @"Global\HWiNFO_SENS_SM2";
    private const string LocalSharedMemName = @"Local\HWiNFO_SENS_SM2";
    private const uint SignatureHWiS = 0x53695748;

    public string ProviderName => "HWiNFO64 Shared Memory";
    public bool IsAvailable { get; private set; }
    public string? LastError { get; private set; }
    public int LastReadingCount { get; private set; }

    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => ReadSync(cancellationToken), cancellationToken);
    }

    private IReadOnlyList<SensorReading> ReadSync(CancellationToken ct)
    {
        IsAvailable = false;
        LastError = null;
        LastReadingCount = 0;

        try
        {
            using var mmf = OpenSharedMemory();
            using var stream = mmf.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);

            var header = new byte[44];
            if (stream.Read(header, 0, header.Length) < 44)
            {
                LastError = "Cabecalho da memoria compartilhada incompleto.";
                return [];
            }

            if (BitConverter.ToUInt32(header, 0) != SignatureHWiS)
            {
                LastError = "Assinatura HWiS invalida.";
                return [];
            }

            var offsetReadings = BitConverter.ToUInt32(header, 32);
            var sizeReading = BitConverter.ToUInt32(header, 36);
            var numReadings = BitConverter.ToUInt32(header, 40);
            if (sizeReading < 316 || numReadings > 16384)
            {
                LastError = $"Layout HWiNFO inesperado (sizeReading={sizeReading}, numReadings={numReadings}).";
                return [];
            }

            var totalBytes = (int)Math.Min(stream.Capacity, (long)offsetReadings + ((long)numReadings * sizeReading));
            var fullBuffer = new byte[totalBytes];
            stream.Seek(0, SeekOrigin.Begin);
            var totalRead = stream.Read(fullBuffer, 0, totalBytes);
            if (totalRead < 44) return [];

            ct.ThrowIfCancellationRequested();
            var entries = ParseBuffer(fullBuffer.AsSpan(0, totalRead).ToArray(), ProviderName);
            LastReadingCount = entries.Count;
            IsAvailable = entries.Count > 0;
            if (!IsAvailable) LastError = "Memoria compartilhada aberta, mas sem leituras validas.";
            return entries;
        }
        catch (FileNotFoundException)
        {
            IsAvailable = false;
            LastError = "HWiNFO64 Shared Memory nao encontrado (Global/Local).";
            return [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IsAvailable = false;
            LastError = $"{ex.GetType().Name}: {ex.Message}";
            return [];
        }
    }

    private static MemoryMappedFile OpenSharedMemory()
    {
        try
        {
            return MemoryMappedFile.OpenExisting(GlobalSharedMemName, MemoryMappedFileRights.Read);
        }
        catch (FileNotFoundException)
        {
            return MemoryMappedFile.OpenExisting(LocalSharedMemName, MemoryMappedFileRights.Read);
        }
    }

    public static IReadOnlyList<SensorReading> ParseBuffer(byte[] buffer, string providerName = "HWiNFO64 Shared Memory")
    {
        var entries = new List<SensorReading>();
        if (buffer.Length < 44) return entries;
        if (BitConverter.ToUInt32(buffer, 0) != SignatureHWiS) return entries;

        var offsetSensors = BitConverter.ToUInt32(buffer, 20);
        var sizeSensor = BitConverter.ToUInt32(buffer, 24);
        var numSensors = BitConverter.ToUInt32(buffer, 28);
        var offsetReadings = BitConverter.ToUInt32(buffer, 32);
        var sizeReading = BitConverter.ToUInt32(buffer, 36);
        var numReadings = BitConverter.ToUInt32(buffer, 40);

        if (sizeSensor < 264 || sizeReading < 316 || numSensors > 2048 || numReadings > 16384)
            return entries;

        var sensorNames = new string[numSensors];
        for (uint i = 0; i < numSensors; i++)
        {
            var pos = (long)offsetSensors + ((long)i * sizeSensor);
            if (pos + 264 > buffer.Length) break;
            var origName = ReadLatin1Z(buffer, (int)pos + 8, 128);
            var userName = ReadLatin1Z(buffer, (int)pos + 136, 128);
            sensorNames[i] = !string.IsNullOrEmpty(origName) ? origName : userName;
        }

        for (uint i = 0; i < numReadings; i++)
        {
            var pos = (long)offsetReadings + ((long)i * sizeReading);
            if (pos + 292 > buffer.Length) break;

            var rType = BitConverter.ToInt32(buffer, (int)pos);
            var sensorIdx = BitConverter.ToUInt32(buffer, (int)pos + 4);
            var labelOrig = ReadLatin1Z(buffer, (int)pos + 12, 128);
            var labelUser = ReadLatin1Z(buffer, (int)pos + 140, 128);
            var unit = ReadLatin1Z(buffer, (int)pos + 268, 16);
            var val = BitConverter.ToDouble(buffer, (int)pos + 284);

            if (double.IsNaN(val) || double.IsInfinity(val)) continue;

            var hw = sensorIdx < numSensors && !string.IsNullOrEmpty(sensorNames[sensorIdx])
                ? sensorNames[sensorIdx]
                : "Sistema";

            // Prioriza labelOrig (ingles canonico) para funcionar independente do idioma da UI do HWiNFO64
            var canonicalName = !string.IsNullOrEmpty(labelOrig) ? labelOrig : labelUser;

            entries.Add(new SensorReading(
                providerName,
                hw,
                canonicalName,
                MapCategory(rType, unit),
                val,
                unit));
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
