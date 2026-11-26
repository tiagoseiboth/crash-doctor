using System.Runtime.InteropServices;
using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.Sensors;

public sealed class AmdAdlProvider : ISensorProvider, IDisposable
{
    private const string DllName = "atiadlxx.dll";
    private const int AdlOk = 0;
    private const int AdlMaxPath = 256;
    private const int AdlPmLogMaxSensors = 256;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AdlMainMallocCallback(int iSize);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct AdlAdapterInfo
    {
        public int iSize;
        public int iAdapterIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)]
        public string strUDID;
        public int iBusNumber;
        public int iDeviceNumber;
        public int iFunctionNumber;
        public int iVendorID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)]
        public string strAdapterName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)]
        public string strDisplayName;
        public int iPresent;
        public int iExist;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)]
        public string strDriverPath;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)]
        public string strDriverPathExt;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = AdlMaxPath)]
        public string strPNPString;
        public int iOSDisplayIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdlSingleSensorData
    {
        public int supported;
        public int value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdlPmLogDataOutput
    {
        public int size;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = AdlPmLogMaxSensors)]
        public AdlSingleSensorData[] sensors;
    }

    private enum AdlSensorType
    {
        TempEdge = 8,
        LoadGfx = 19,
        GfxVoltage = 21,
        AsicPower = 23,
        TempHotspot = 27,
        BoardPower = 48
    }

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Main_Control_Create(AdlMainMallocCallback callback, int iEnumConnectedAdapters, out IntPtr context);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Main_Control_Destroy(IntPtr context);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int lpNumAdapters);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr lpInfo, int iInputSize);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int iAdapterIndex, ref AdlPmLogDataOutput lpDataOutput);

    private readonly AdlMainMallocCallback _mallocDelegate;
    private readonly List<IntPtr> _allocations = [];
    private readonly List<(int AdapterIndex, string Name, string PciBusId)> _adapters = [];
    private IntPtr _context;

    public string ProviderName => "AMD ADL";
    public bool IsAvailable { get; private set; }

    public AmdAdlProvider()
    {
        _mallocDelegate = size =>
        {
            var ptr = Marshal.AllocHGlobal(size);
            _allocations.Add(ptr);
            return ptr;
        };
        TryInitialize();
    }

    private void TryInitialize()
    {
        try
        {
            if (ADL2_Main_Control_Create(_mallocDelegate, 1, out _context) != AdlOk || _context == IntPtr.Zero)
                return;

            if (ADL2_Adapter_NumberOfAdapters_Get(_context, out var count) != AdlOk || count <= 0)
                return;

            var structSize = Marshal.SizeOf<AdlAdapterInfo>();
            var buf = Marshal.AllocHGlobal(structSize * count);
            try
            {
                if (ADL2_Adapter_AdapterInfo_Get(_context, buf, structSize * count) != AdlOk) return;
                var seenBus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < count; i++)
                {
                    var info = Marshal.PtrToStructure<AdlAdapterInfo>(new IntPtr(buf.ToInt64() + (long)i * structSize));
                    if (info.iVendorID != 1002 && info.iVendorID != 0x1002) continue;
                    if (info.iPresent == 0 && info.iExist == 0) continue;

                    var pciId = $"PCI:{info.iBusNumber:X2}:{info.iDeviceNumber:X2}";
                    if (!seenBus.Add(pciId)) continue;

                    var name = string.IsNullOrWhiteSpace(info.strAdapterName) ? "AMD Radeon GPU" : info.strAdapterName.Trim();
                    _adapters.Add((info.iAdapterIndex, name, pciId));
                }

                IsAvailable = _adapters.Count > 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            IsAvailable = false;
        }
        catch
        {
            IsAvailable = false;
        }
    }

    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => ReadSync(cancellationToken), cancellationToken);
    }

    private IReadOnlyList<SensorReading> ReadSync(CancellationToken ct)
    {
        var list = new List<SensorReading>();
        if (!IsAvailable || _context == IntPtr.Zero) return list;

        foreach (var (index, name, pciId) in _adapters)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var pm = new AdlPmLogDataOutput
                {
                    sensors = new AdlSingleSensorData[AdlPmLogMaxSensors],
                    size = Marshal.SizeOf<AdlPmLogDataOutput>()
                };

                if (ADL2_New_QueryPMLogData_Get(_context, index, ref pm) != AdlOk || pm.sensors is null)
                    continue;

                AddIfSupported(list, pm, AdlSensorType.TempEdge, name, "GPU Core (Edge)", SensorCategory.Temperature, "°C", pciId);
                AddIfSupported(list, pm, AdlSensorType.TempHotspot, name, "GPU Hotspot", SensorCategory.Temperature, "°C", pciId);
                AddIfSupported(list, pm, AdlSensorType.LoadGfx, name, "GPU Load", SensorCategory.Load, "%", pciId);
                var pwr = ReadSupported(pm, AdlSensorType.BoardPower) ?? ReadSupported(pm, AdlSensorType.AsicPower);
                if (pwr.HasValue)
                    list.Add(new SensorReading(ProviderName, name, "GPU Power", SensorCategory.Power, pwr.Value, "W", pciId));
            }
            catch { }
        }

        return list;
    }

    private void AddIfSupported(
        List<SensorReading> list,
        AdlPmLogDataOutput pm,
        AdlSensorType sensor,
        string hw,
        string label,
        SensorCategory cat,
        string unit,
        string hwId)
    {
        var val = ReadSupported(pm, sensor);
        if (val.HasValue)
            list.Add(new SensorReading(ProviderName, hw, label, cat, val.Value, unit, hwId));
    }

    private static double? ReadSupported(AdlPmLogDataOutput pm, AdlSensorType sensor)
    {
        var idx = (int)sensor;
        if (idx < 0 || idx >= pm.sensors.Length) return null;
        return pm.sensors[idx].supported != 0 ? pm.sensors[idx].value : null;
    }

    public void Dispose()
    {
        if (_context != IntPtr.Zero)
        {
            try { _ = ADL2_Main_Control_Destroy(_context); } catch { }
            _context = IntPtr.Zero;
        }
        foreach (var ptr in _allocations)
        {
            try { Marshal.FreeHGlobal(ptr); } catch { }
        }
        _allocations.Clear();
    }
}
