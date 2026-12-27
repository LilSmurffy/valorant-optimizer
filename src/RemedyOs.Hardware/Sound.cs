using System.Runtime.InteropServices;

namespace RemedyOs.Hardware;

public enum SoundState { Active, Disabled, Unplugged }

/// <param name="Bits">Of one sample.</param>
public sealed record SoundFormat(int Channels, int Bits, int Hertz)
{
    public override string ToString() => $"{Channels switch { 1 => "Mono", 2 => "Stereo", 6 => "5.1", 8 => "7.1", _ => $"{Channels} channels" }}, {Bits} bit, {Hertz / 1000.0:0.#} kHz";
}

/// <summary>One place where sound comes out or goes in.</summary>
/// <param name="Volume">0 to 100, like the slider in Windows. Null when it is not active.</param>
/// <param name="PeriodMs">How often Windows hands sound over, normally and at best. This is one part of the delay, not all of it.</param>
/// <param name="HasEffects">False when Windows' sound enhancements are switched off for it. Null when the driver does not say.</param>
public sealed record SoundDevice(string Id, string Name, string Hardware, bool IsInput, SoundState State, bool IsDefault, bool IsForCalls, int? Volume, bool? IsMuted, SoundFormat? Format, (double Usual, double Least)? PeriodMs, bool? HasEffects);

public interface ISoundDevices
{
    IReadOnlyList<SoundDevice> List();
    void SetVolume(string id, int percent);
    void SetMuted(string id, bool isMuted);
}

/// <summary>Sound devices through the interface that the volume control of Windows uses itself.</summary>
public sealed class SoundDevices : ISoundDevices
{
    private const int All = 2, Everywhere = 23, ReadOnly = 0;
    private const uint IsActive = 1, IsDisabled = 2, IsUnplugged = 8;
    private static readonly PropertyKey Name = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14), Hardware = new(new("026e516e-b814-414b-83cd-856d6fef4822"), 2), Description = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 2),
        DeviceFormat = new(new("f19f064d-082c-4e27-bc73-6882a1bb8e4c"), 0), NoEffects = new(new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 5);

    public IReadOnlyList<SoundDevice> List()
    {
        var all = (IDeviceEnumerator)(object)new DeviceEnumerator();
        var list = new List<SoundDevice>();
        try
        {
            string? Default(int flow, int role) { if (all.GetDefaultAudioEndpoint(flow, role, out var d) != 0) return null; try { d.GetId(out var id); return id; } finally { Free(d); } }
            foreach (var flow in new[] { 0, 1 })
            {
                var (standard, calls) = (Default(flow, 1), Default(flow, 2));
                Check(all.EnumAudioEndpoints(flow, IsActive | IsDisabled | IsUnplugged, out var found));
                Check(found.GetCount(out var count));
                for (var i = 0u; i < count; i++)
                {
                    if (found.Item(i, out var device) != 0) continue;
                    try { list.Add(Read(device, flow == 1, standard, calls)); } catch (COMException) { /* unplugged just now */ } finally { Free(device); }
                }
                Free(found);
            }
        }
        finally { Free(all); }
        return [.. list.OrderBy(d => d.IsInput).ThenBy(d => d.State).ThenByDescending(d => d.IsDefault).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static SoundDevice Read(IDevice device, bool isInput, string? standard, string? calls)
    {
        Check(device.GetId(out var id)); Check(device.GetState(out var state)); Check(device.OpenPropertyStore(ReadOnly, out var store));
        try
        {
            int? volume = null; bool? muted = null; (double, double)? period = null;
            if (state == IsActive)
            {
                if (Activate<IEndpointVolume>(device) is { } control)
                {
                    if (control.GetMasterVolumeLevelScalar(out var level) == 0) volume = (int)Math.Round(level * 100);
                    if (control.GetMute(out var silent) == 0) muted = silent;
                    Free(control);
                }
                if (Activate<IAudioClient>(device) is { } client)
                {
                    const double ticksPerMs = 10_000;
                    if (client.GetDevicePeriod(out var usual, out var least) == 0) period = (usual / ticksPerMs, least / ticksPerMs);
                    Free(client);
                }
            }
            return new(id, Text(store, Description) ?? Text(store, Name) ?? "Unknown device", Text(store, Hardware)?.Trim() ?? "", isInput, state switch { IsActive => SoundState.Active, IsDisabled => SoundState.Disabled, _ => SoundState.Unplugged },
                id == standard, id == calls, volume, muted, ReadFormat(store), period, Number(store, NoEffects) is { } off ? off == 0 : null);
        }
        finally { Free(store); }
    }

    public void SetVolume(string id, int percent) => With(id, v => Check(v.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, 0)));
    public void SetMuted(string id, bool isMuted) => With(id, v => { var result = v.SetMute(isMuted, 0); if (result < 0) Marshal.ThrowExceptionForHR(result); });

    private static void With(string id, Action<IEndpointVolume> action)
    {
        var all = (IDeviceEnumerator)(object)new DeviceEnumerator();
        try
        {
            Check(all.GetDevice(id, out var device));
            try { var volume = Activate<IEndpointVolume>(device) ?? throw new InvalidOperationException("This sound device is not connected any more."); try { action(volume); } finally { Free(volume); } } finally { Free(device); }
        }
        finally { Free(all); }
    }

    private static T? Activate<T>(IDevice device) where T : class { var id = typeof(T).GUID; return device.Activate(id, Everywhere, 0, out var made) == 0 ? (T)made : null; }
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    private static void Free(object? thing) { if (thing is not null && Marshal.IsComObject(thing)) Marshal.ReleaseComObject(thing); }

    // ---------- Properties ----------

    private const ushort IsText = 31, IsNumber = 19, IsBlob = 65;

    private static T? With<T>(IPropertyStore store, PropertyKey key, Func<PropertyValue, T?> read)
    {
        if (store.GetValue(key, out var value) != 0) return default;
        try { return read(value); } finally { PropVariantClear(ref value); }
    }
    private static string? Text(IPropertyStore store, PropertyKey key) => With(store, key, v => v.Type == IsText ? Marshal.PtrToStringUni(v.Pointer) : null);
    private static uint? Number(IPropertyStore store, PropertyKey key) => With<uint?>(store, key, v => v.Type == IsNumber ? (uint)v.Pointer : null);
    private static SoundFormat? ReadFormat(IPropertyStore store) => With(store, DeviceFormat, v =>
    {
        if (v.Type != IsBlob || (uint)v.Pointer < 18) return null;
        var data = new byte[(uint)v.Pointer];
        Marshal.Copy(v.Second, data, 0, data.Length);
        return ParseFormat(data);
    });

    /// <summary>WAVEFORMATEX, or the longer WAVEFORMATEXTENSIBLE, which knows how many of the bits are used.</summary>
    internal static SoundFormat? ParseFormat(byte[] data)
    {
        const ushort extensible = 0xFFFE;
        if (data.Length < 16) return null;
        var (channels, rate, bits) = (BitConverter.ToUInt16(data, 2), BitConverter.ToInt32(data, 4), (int)BitConverter.ToUInt16(data, 14));
        if (BitConverter.ToUInt16(data, 0) == extensible && data.Length >= 20 && BitConverter.ToUInt16(data, 18) is > 0 and var valid) bits = valid;
        return channels == 0 || rate <= 0 ? null : new(channels, bits, rate);
    }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropertyValue value);

    [StructLayout(LayoutKind.Sequential)] private readonly record struct PropertyKey(Guid Set, uint Number);
    [StructLayout(LayoutKind.Sequential)] private struct PropertyValue { public ushort Type, R1, R2, R3; public nint Pointer, Second; }

    [ComImport, Guid("bcde0395-e52f-467c-8e3d-c4579291692e")] private sealed class DeviceEnumerator;

    [ComImport, Guid("a95664d2-9614-4f35-a746-de8db63617e6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint states, out IDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0bd7a1be-7a1a-44db-8397-cc5392387b5e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceCollection { [PreserveSig] int GetCount(out uint count); [PreserveSig] int Item(uint number, out IDevice device); }

    [ComImport, Guid("d666063f-1587-4e43-81f1-b948e807363f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(in Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object made);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore { [PreserveSig] int GetCount(out uint count); [PreserveSig] int GetAt(uint number, out PropertyKey key); [PreserveSig] int GetValue(in PropertyKey key, out PropertyValue value); }

    [ComImport, Guid("5cdf2c82-841e-4546-9722-0cf74078229a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint notify);
        [PreserveSig] int UnregisterControlChangeNotify(nint notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float decibel, nint context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibel);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibel, nint context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, nint context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibel);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, nint context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
    }

    [ComImport, Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int mode, uint flags, long duration, long period, nint format, nint session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int mode, nint format, out nint closest);
        [PreserveSig] int GetMixFormat(out nint format);
        [PreserveSig] int GetDevicePeriod(out long usual, out long least);
    }
}

/// <summary>For the sandbox: shows the real devices, and keeps changes of the volume to itself.</summary>
public sealed class PretendSound(ISoundDevices real) : ISoundDevices
{
    private readonly Dictionary<string, int> _volumes = [];
    private readonly Dictionary<string, bool> _muted = [];
    public IReadOnlyList<SoundDevice> List() => [.. real.List().Select(d => d with { Volume = d.Volume is null ? null : _volumes.GetValueOrDefault(d.Id, d.Volume.Value), IsMuted = d.IsMuted is null ? null : _muted.GetValueOrDefault(d.Id, d.IsMuted.Value) })];
    public void SetVolume(string id, int percent) => _volumes[id] = Math.Clamp(percent, 0, 100);
    public void SetMuted(string id, bool isMuted) => _muted[id] = isMuted;
}
