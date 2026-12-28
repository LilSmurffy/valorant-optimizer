using System.Runtime.InteropServices;

namespace RemedyOs.Hardware;

/// <summary>Asks DXCore, a documented part of Windows since version 2004, which graphics chips are built into the processor.</summary>
internal static unsafe class GraphicsAdapters
{
    public sealed record Facts(bool? IsIntegrated, long? MemoryBytes)
    {
        /// <summary>It can be unplugged while Windows runs, such as a graphics card in a box of its own.</summary>
        public bool? IsDetachable { get; init; }
        /// <summary>The identity of the device, so that two cards with the same name are told apart.</summary>
        public string? DeviceId { get; init; }
    }

    private static readonly Guid FactoryId = new("78ee5945-c36e-4b13-a669-005dd11c0f06"), ListId = new("526c7776-40e9-459b-b711-f32ad76dfc28"), AdapterId = new("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), Direct3D11 = new("8c47866b-7583-450d-f0f0-6bada895af4b");
    private const uint Luid = 0, Detachable = 13, Description = 2, DedicatedMemory = 7, IsHardware = 11, Integrated = 12;

    [DllImport("dxcore.dll")] private static extern int DXCoreCreateAdapterFactory(in Guid id, out nint factory);

    /// <summary>By the name of the chip. Empty where DXCore is missing.</summary>
    public static Dictionary<string, Facts> Read()
    {
        var byName = new Dictionary<string, Facts>();
        foreach (var (name, facts) in ReadAll()) byName[name] = facts;
        return byName;
    }

    /// <summary>Every graphics chip that is hardware. Empty where DXCore is missing.</summary>
    public static IReadOnlyList<(string Name, Facts Facts)> ReadAll()
    {
        var found = new List<(string, Facts)>();
        nint factory = 0, list = 0;
        try
        {
            if (DXCoreCreateAdapterFactory(FactoryId, out factory) < 0) return found;
            Guid kind = Direct3D11, id = ListId;
            if (((delegate* unmanaged[Stdcall]<nint, uint, Guid*, Guid*, nint*, int>)Method(factory, 3))(factory, 1, &kind, &id, &list) < 0) return found;
            var count = ((delegate* unmanaged[Stdcall]<nint, uint>)Method(list, 4))(list);
            for (uint i = 0; i < count; i++)
            {
                nint adapter = 0;
                var adapterId = AdapterId;
                if (((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)Method(list, 3))(list, i, &adapterId, &adapter) < 0) continue;
                try
                {
                    if (Get(adapter, IsHardware) is not [1, ..] || Get(adapter, Description) is not { } text) continue;
                    var name = System.Text.Encoding.UTF8.GetString(text).TrimEnd('\0');
                    found.Add((name, new(Get(adapter, Integrated) is [var flag, ..] ? flag != 0 : null, Get(adapter, DedicatedMemory) is { Length: 8 } bytes ? BitConverter.ToInt64(bytes) : null)
                    {
                        IsDetachable = Get(adapter, Detachable) is [var detach, ..] ? detach != 0 : null, DeviceId = Get(adapter, Luid) is { Length: 8 } luid ? Screens.DeviceOf(luid) : null,
                    }));
                }
                finally { Marshal.Release(adapter); }
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { /* an older Windows: the chips are then shown without these facts */ }
        finally { if (list != 0) Marshal.Release(list); if (factory != 0) Marshal.Release(factory); }
        return found;
    }

    private static void* Method(nint instance, int index) => (*(void***)instance)[index];

    private static byte[]? Get(nint adapter, uint property)
    {
        if (((delegate* unmanaged[Stdcall]<nint, uint, byte>)Method(adapter, 5))(adapter, property) == 0) return null;
        nuint size = 0;
        if (((delegate* unmanaged[Stdcall]<nint, uint, nuint*, int>)Method(adapter, 7))(adapter, property, &size) < 0 || size is 0 or > 4096) return null;
        var data = new byte[size];
        fixed (byte* at = data) return ((delegate* unmanaged[Stdcall]<nint, uint, nuint, void*, int>)Method(adapter, 6))(adapter, property, size, at) < 0 ? null : data;
    }
}
