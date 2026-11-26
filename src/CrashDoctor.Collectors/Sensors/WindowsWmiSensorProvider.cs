using System.Management;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class WindowsWmiSensorProvider : ISensorProvider
{
    public string ProviderName => "Windows WMI/SMART";
    public bool IsAvailable => true;

    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => ReadSync(cancellationToken), cancellationToken);
    }

    private IReadOnlyList<SensorReading> ReadSync(CancellationToken ct)
    {
        var readings = new List<SensorReading>();

        try
        {
            using var cpuSearcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT Name, LoadPercentage FROM Win32_Processor");
            foreach (ManagementObject mo in cpuSearcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                if (mo["LoadPercentage"] is not null)
                {
                    var load = Convert.ToDouble(mo["LoadPercentage"]);
                    readings.Add(new SensorReading(ProviderName, mo["Name"]?.ToString()?.Trim() ?? "CPU", "CPU Load", SensorCategory.Load, load, "%"));
                }
            }
        }
        catch { }

        try
        {
            using var storageSearcher = new ManagementObjectSearcher(@"ROOT\Microsoft\Windows\Storage",
                "SELECT DeviceId, Temperature FROM MSFT_StorageReliabilityCounter");
            foreach (ManagementObject mo in storageSearcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                if (mo["Temperature"] is not null)
                {
                    var temp = Convert.ToDouble(mo["Temperature"]);
                    if (temp is > 0 and < 120)
                        readings.Add(new SensorReading(ProviderName, $"Disco {mo["DeviceId"]}", "Drive Temperature", SensorCategory.Temperature, temp, "°C"));
                }
            }
        }
        catch { }

        try
        {
            using var acpiSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            foreach (ManagementObject mo in acpiSearcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                if (mo["CurrentTemperature"] is not null)
                {
                    var kelvinTenths = Convert.ToDouble(mo["CurrentTemperature"]);
                    var celsius = (kelvinTenths / 10.0) - 273.15;
                    if (celsius is > 0 and < 125)
                        readings.Add(new SensorReading(ProviderName, "ACPI", "ACPI Thermal Zone", SensorCategory.Temperature, Math.Round(celsius, 1), "°C"));
                }
            }
        }
        catch { }

        return readings;
    }
}
