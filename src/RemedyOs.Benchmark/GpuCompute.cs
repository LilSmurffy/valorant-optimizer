using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RemedyOs.Benchmark;

/// <summary>
/// Lets each graphics chip do plain arithmetic through Direct3D 11, for a rough speed in billions of operations per
/// second. Work goes in short pieces, so that the screen stays usable and Windows does not reset the driver.
/// </summary>
public static unsafe class GpuCompute
{
    private const int Groups = 256, GroupSize = 256, Iterations = 512, Chains = 4;
    // "precise" matters: without it, Intel's driver merges steps of the loop, and the result is higher than the chip can do
    private const string Shader = """
        RWStructuredBuffer<float4> result : register(u0);
        [numthreads(256, 1, 1)]
        void main(uint3 id : SV_DispatchThreadID)
        {
            precise float4 a = id.x * 1e-7 + float4(1, 2, 3, 4), b = a + 0.1, c = a + 0.2, d = a + 0.3;
            const float4 m = 0.999, n = 0.001;
            [loop] for (uint i = 0; i < 512; i++) { a = mad(a, m, n); b = mad(b, m, n); c = mad(c, m, n); d = mad(d, m, n); }
            result[id.x & 1023] = a + b + c + d;
        }
        """;

    private static readonly Guid FactoryId = new("770aae78-f26f-4dba-a829-253c83d1b387");

    [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(in Guid id, out nint factory);
    [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, int* levels, uint levelCount, uint sdk, out nint device, out int level, out nint context);
    [DllImport("d3dcompiler_47.dll")] private static extern int D3DCompile(byte* source, nuint length, nint name, nint defines, nint include, byte* entry, byte* target, uint flags1, uint flags2, out nint code, out nint errors);

    // COM objects are called through their tables, which saves a graphics library just for this
    private static void* Method(nint obj, int index) => (*(void***)obj)[index];
    private static void Release(nint obj) { if (obj != 0) ((delegate* unmanaged<nint, uint>)Method(obj, 2))(obj); }
    private static void Check(int code) => Marshal.ThrowExceptionForHR(code);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        public fixed char Name[128];
        public uint Vendor, Device, SubSystem, Revision;
        public nuint Video, System, Shared;
        public long Luid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)] private struct BufferDescription { public uint Bytes; public int Usage; public uint Bind, Cpu, Misc, Stride; }
    [StructLayout(LayoutKind.Sequential)] private struct QueryDescription { public int Kind; public uint Misc; }

    public static Task<IReadOnlyList<Measurement>> RunAsync(CancellationToken cancel) =>
        Task.Factory.StartNew<IReadOnlyList<Measurement>>(() => Run(cancel), cancel, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static List<Measurement> Run(CancellationToken cancel)
    {
        const uint software = 2;
        var results = new List<Measurement>();
        Exception? problem = null;
        Check(CreateDXGIFactory1(FactoryId, out var factory));
        try
        {
            for (uint i = 0; ; i++)
            {
                nint adapter;
                if (((delegate* unmanaged<nint, uint, nint*, int>)Method(factory, 12))(factory, i, &adapter) != 0) return results.Count == 0 && problem is not null ? throw problem : results;
                try
                {
                    AdapterDescription about;
                    Check(((delegate* unmanaged<nint, AdapterDescription*, int>)Method(adapter, 10))(adapter, &about));
                    if ((about.Flags & software) != 0) continue;
                    var name = new string(about.Name);
                    if (results.Exists(r => r.Name == name)) continue;   // the same chip can be listed once per screen
                    results.Add(Measure(adapter, name, cancel));
                }
                catch (Exception e) when (e is COMException or ArgumentException or NotImplementedException) { problem = e; }   // an old or busy chip must not hide the result of the other one
                finally { Release(adapter); }
            }
        }
        finally { Release(factory); }
    }

    private static Measurement Measure(nint adapter, string name, CancellationToken cancel)
    {
        // Without this, some drivers start with a quick, slow version of the program and keep the good one for the next start.
        // The first test after an update was then up to four times too low
        const uint noBackgroundOptimizing = 8;   // D3D11_CREATE_DEVICE_PREVENT_INTERNAL_THREADING_OPTIMIZATIONS
        const uint sdk = 7, unorderedAccess = 0x80, structured = 0x40;
        nint context = 0, code = 0, errors = 0, shader = 0, buffer = 0, view = 0, query = 0;
        var level = 0xb000;
        Check(D3D11CreateDevice(adapter, 0, 0, noBackgroundOptimizing, &level, 1, sdk, out var device, out _, out context));
        try
        {
            var source = Encoding.ASCII.GetBytes(Shader);
            fixed (byte* s = source, entry = "main\0"u8, target = "cs_5_0\0"u8)
                if (D3DCompile(s, (nuint)source.Length, 0, 0, 0, entry, target, 0, 0, out code, out errors) != 0) throw new InvalidOperationException("The graphics test could not be prepared.");
            var bytes = ((delegate* unmanaged<nint, void*>)Method(code, 3))(code);
            var length = ((delegate* unmanaged<nint, nuint>)Method(code, 4))(code);
            Check(((delegate* unmanaged<nint, void*, nuint, nint, nint*, int>)Method(device, 18))(device, bytes, length, 0, &shader));
            var description = new BufferDescription { Bytes = 1024 * 16, Bind = unorderedAccess, Misc = structured, Stride = 16 };
            Check(((delegate* unmanaged<nint, BufferDescription*, void*, nint*, int>)Method(device, 3))(device, &description, null, &buffer));
            Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)Method(device, 8))(device, buffer, null, &view));
            var ask = new QueryDescription();   // kind 0: "everything before this is done"
            Check(((delegate* unmanaged<nint, QueryDescription*, nint*, int>)Method(device, 24))(device, &ask, &query));
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, void>)Method(context, 68))(context, 0, 1, &view, null);
            ((delegate* unmanaged<nint, nint, nint*, uint, void>)Method(context, 69))(context, shader, null, 0);

            var waiting = query;
            double Piece(int dispatches)
            {
                cancel.ThrowIfCancellationRequested();
                var clock = Stopwatch.StartNew();
                for (var i = 0; i < dispatches; i++) ((delegate* unmanaged<nint, uint, uint, uint, void>)Method(context, 41))(context, Groups, 1, 1);
                ((delegate* unmanaged<nint, nint, void>)Method(context, 28))(context, waiting);
                int done, state;
                while ((state = ((delegate* unmanaged<nint, nint, void*, uint, uint, int>)Method(context, 29))(context, waiting, &done, 4, 0)) == 1) Thread.Sleep(0);
                Check(state);
                return clock.Elapsed.TotalSeconds;
            }

            // Find a piece that takes about 20 ms, then warm up: graphics chips need a moment to reach full speed
            var size = 1;
            while (size < 1 << 16 && Piece(size) < 0.015) size *= 2;
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 1000;) Piece(size);
            var speeds = new double[3];
            for (var run = 0; run < speeds.Length; run++)
            {
                double seconds = 0;
                long pieces = 0;
                for (; seconds < 1; pieces++) seconds += Piece(size);
                speeds[run] = pieces * size * (double)Groups * GroupSize * Iterations * Chains * 4 * 2 / seconds / 1e9;
            }
            Array.Sort(speeds);
            return new($"gpu-exact-{name}", name, speeds[1], "billion operations/s", 100 * (speeds[2] - speeds[0]) / speeds[1]);
        }
        finally { foreach (var obj in new[] { query, view, buffer, shader, errors, code, context, device }) Release(obj); }
    }
}
