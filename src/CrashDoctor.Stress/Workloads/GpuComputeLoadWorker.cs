using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CrashDoctor.Stress.Workloads;

public static class GpuComputeLoadWorker
{
    private const string ComputeHlsl = """
        RWStructuredBuffer<float> OutputBuf : register(u0);
        [numthreads(64, 1, 1)]
        void CSMain(uint3 dtid : SV_DispatchThreadID)
        {
            float v = (float)(dtid.x + 1);
            for (int i = 0; i < 256; i++)
            {
                v = mad(v, 1.0001f, 0.5f);
                v = sqrt(abs(v)) + 0.25f;
            }
            OutputBuf[dtid.x] = v;
        }
        """;

    public static Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => RunSync(cancellationToken), cancellationToken);
    }

    private static bool RunSync(CancellationToken ct)
    {
        try
        {
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            IDXGIAdapter1? chosen = null;
            long bestDedicatedVram = 0;

            for (int i = 0; factory.EnumAdapters1(i, out var adapter).Success; i++)
            {
                var desc = adapter.Description1;
                if ((desc.Flags & AdapterFlags.Software) != 0)
                {
                    adapter.Dispose();
                    continue;
                }

                long vram = desc.DedicatedVideoMemory;
                if (vram >= bestDedicatedVram)
                {
                    chosen?.Dispose();
                    chosen = adapter;
                    bestDedicatedVram = vram;
                }
                else
                {
                    adapter.Dispose();
                }
            }

            using var adapterGuard = chosen;
            var res = D3D11.D3D11CreateDevice(
                chosen,
                chosen is null ? DriverType.Hardware : DriverType.Unknown,
                DeviceCreationFlags.None,
                [FeatureLevel.Level_11_0],
                out var device);

            if (res.Failure || device is null) return false;
            using var dev = device;
            using var ctx = dev.ImmediateContext;

            var bytecode = Compiler.Compile(ComputeHlsl, "CSMain", "stress.hlsl", "cs_5_0");
            using var cs = dev.CreateComputeShader(bytecode.Span);

            const int elementCount = 65536;
            using var buffer = dev.CreateBuffer(new BufferDescription
            {
                ByteWidth = elementCount * Marshal.SizeOf<float>(),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.UnorderedAccess,
                MiscFlags = ResourceOptionFlags.BufferStructured,
                StructureByteStride = Marshal.SizeOf<float>()
            });
            using var uav = dev.CreateUnorderedAccessView(buffer);

            ctx.CSSetShader(cs);
            ctx.CSSetUnorderedAccessViews(0, [uav]);

            while (!ct.IsCancellationRequested)
            {
                ctx.Dispatch(elementCount / 64, 1, 1);
                ctx.Flush();
                Thread.Sleep(4);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
