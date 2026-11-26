using System.Runtime.InteropServices;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class NvidiaNvmlProvider : ISensorProvider, IDisposable
{
    private const string DllName = "nvml.dll";
    private const int NvmlSuccess = 0;
    private const int NvmlTemperatureGpu = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint gpu;
        public uint memory;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct NvmlPciInfo
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string busIdLegacy;
        public uint domain;
        public uint bus;
        public uint device;
        public uint pciDeviceId;
        public uint pciSubSystemId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string busId;
    }

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlInit_v2();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlShutdown();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetName(IntPtr device, byte[] name, uint length);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMw);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetPciInfo_v3(IntPtr device, out NvmlPciInfo pci);

    private bool _initialized;
    public string ProviderName => "NVIDIA NVML";
    public bool IsAvailable => _initialized;

    public NvidiaNvmlProvider()
    {
        try
        {
            _initialized = nvmlInit_v2() == NvmlSuccess;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _initialized = false;
        }
    }

    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => ReadSync(cancellationToken), cancellationToken);
    }

    private IReadOnlyList<SensorReading> ReadSync(CancellationToken ct)
    {
        var list = new List<SensorReading>();
        if (!_initialized) return list;

        try
        {
            if (nvmlDeviceGetCount_v2(out var count) != NvmlSuccess || count == 0) return list;

            var nameBuf = new byte[96];
            for (uint i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (nvmlDeviceGetHandleByIndex_v2(i, out var handle) != NvmlSuccess) continue;

                var gpuName = $"NVIDIA GPU #{i}";
                if (nvmlDeviceGetName(handle, nameBuf, (uint)nameBuf.Length) == NvmlSuccess)
                {
                    var nullIdx = Array.IndexOf(nameBuf, (byte)0);
                    gpuName = System.Text.Encoding.ASCII.GetString(nameBuf, 0, nullIdx >= 0 ? nullIdx : nameBuf.Length).Trim();
                }

                var hwId = $"NVML:{i}";
                if (nvmlDeviceGetPciInfo_v3(handle, out var pci) == NvmlSuccess)
                    hwId = $"PCI:{pci.bus:X2}:{pci.device:X2}";

                if (nvmlDeviceGetTemperature(handle, NvmlTemperatureGpu, out var temp) == NvmlSuccess)
                    list.Add(new SensorReading(ProviderName, gpuName, "GPU Core (Edge)", SensorCategory.Temperature, temp, "°C", hwId));

                if (nvmlDeviceGetPowerUsage(handle, out var powerMw) == NvmlSuccess)
                    list.Add(new SensorReading(ProviderName, gpuName, "GPU Power", SensorCategory.Power, powerMw / 1000.0, "W", hwId));

                if (nvmlDeviceGetUtilizationRates(handle, out var util) == NvmlSuccess)
                    list.Add(new SensorReading(ProviderName, gpuName, "GPU Load", SensorCategory.Load, util.gpu, "%", hwId));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Degradacao graciosa se driver reiniciar durante TDR
        }

        return list;
    }

    public void Dispose()
    {
        if (_initialized)
        {
            try { _ = nvmlShutdown(); } catch { }
            _initialized = false;
        }
    }
}
