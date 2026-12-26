using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RemedyOs.Core;

public sealed record PowerSettingId(Guid Subgroup, Guid Setting);

public sealed record PowerPlan(Guid Id, string Name);

public interface IPowerPlans
{
    Guid GetActive();
    IReadOnlyList<PowerPlan> List();
    /// <summary>Plugged-in value, or null when this Windows version does not have the setting.</summary>
    uint? ReadAc(Guid plan, PowerSettingId setting);
    /// <summary>On-battery value. RemedyOs shows it but never changes it.</summary>
    uint? ReadDc(Guid plan, PowerSettingId setting);
    void WriteAc(Guid plan, PowerSettingId setting, uint value);
    /// <summary>Copies a plan to an id chosen by the caller, so the id can be saved before the copy exists.</summary>
    void Duplicate(Guid source, Guid destination, string name, string description);
    void Activate(Guid plan);
    void Delete(Guid plan);
}

public static class PowerPlanExtensions
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    public static bool Exists(this IPowerPlans plans, Guid id) => plans.List().Any(p => p.Id == id);
    public static string NameOf(this IPowerPlans plans, Guid id) => plans.List().FirstOrDefault(p => p.Id == id)?.Name ?? id.ToString();
}

/// <summary>Power plans through powrprof.dll, so nothing depends on the language powercfg prints in.</summary>
public sealed class WindowsPowerPlans : IPowerPlans
{
    private const uint AccessScheme = 16, ErrorNoMoreItems = 259, ErrorMoreData = 234;

    public Guid GetActive()
    {
        Check(PowerGetActiveScheme(0, out var pointer), "read the active power plan");
        try { return Marshal.PtrToStructure<Guid>(pointer); }
        finally { LocalFree(pointer); }
    }

    public IReadOnlyList<PowerPlan> List()
    {
        var plans = new List<PowerPlan>();
        for (uint i = 0; ; i++)
        {
            var id = Guid.Empty;
            uint size = 16;
            var code = PowerEnumerate(0, 0, 0, AccessScheme, i, ref id, ref size);
            if (code == ErrorNoMoreItems) return plans;
            Check(code, "list power plans");
            plans.Add(new PowerPlan(id, ReadName(id)));
        }
    }

    private static string ReadName(Guid plan)
    {
        uint size = 0;
        var code = PowerReadFriendlyName(0, plan, 0, 0, null, ref size);
        if (code is not (0 or ErrorMoreData) || size == 0) return plan.ToString();
        var buffer = new byte[size];
        return PowerReadFriendlyName(0, plan, 0, 0, buffer, ref size) == 0
            ? System.Text.Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0')
            : plan.ToString();
    }

    public uint? ReadAc(Guid plan, PowerSettingId setting) =>
        PowerReadACValueIndex(0, plan, setting.Subgroup, setting.Setting, out var value) == 0 ? value : null;

    public uint? ReadDc(Guid plan, PowerSettingId setting) =>
        PowerReadDCValueIndex(0, plan, setting.Subgroup, setting.Setting, out var value) == 0 ? value : null;

    public void WriteAc(Guid plan, PowerSettingId setting, uint value) =>
        Check(PowerWriteACValueIndex(0, plan, setting.Subgroup, setting.Setting, value), "change a power setting");

    public void Duplicate(Guid source, Guid destination, string name, string description)
    {
        var pointer = Marshal.AllocHGlobal(16);
        try
        {
            Marshal.StructureToPtr(destination, pointer, false);
            var target = pointer;
            Check(PowerDuplicateScheme(0, source, ref target), "copy the power plan");
        }
        finally { Marshal.FreeHGlobal(pointer); }
        Check(PowerWriteFriendlyName(0, destination, 0, 0, name + "\0", (uint)(name.Length + 1) * 2), "name the power plan");
        Check(PowerWriteDescription(0, destination, 0, 0, description + "\0", (uint)(description.Length + 1) * 2), "describe the power plan");
    }

    public void Activate(Guid plan) => Check(PowerSetActiveScheme(0, plan), "switch the power plan");
    public void Delete(Guid plan) => Check(PowerDeleteScheme(0, plan), "delete the power plan");

    private static void Check(uint code, string action)
    {
        if (code != 0) throw new Win32Exception((int)code, $"Windows could not {action}: {new Win32Exception((int)code).Message}");
    }

    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint memory);
    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(nint root, out nint scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(nint root, in Guid scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerDuplicateScheme(nint root, in Guid source, ref nint destination);
    [DllImport("powrprof.dll")] private static extern uint PowerDeleteScheme(nint root, in Guid scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerEnumerate(nint root, nint scheme, nint subgroup, uint access, uint index, ref Guid buffer, ref uint size);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(nint root, in Guid scheme, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(nint root, in Guid scheme, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(nint root, in Guid scheme, in Guid subgroup, in Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadFriendlyName(nint root, in Guid scheme, nint subgroup, nint setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] private static extern uint PowerWriteFriendlyName(nint root, in Guid scheme, nint subgroup, nint setting, string name, uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] private static extern uint PowerWriteDescription(nint root, in Guid scheme, nint subgroup, nint setting, string text, uint size);
}

/// <summary>Real plans for reading, memory for writing. See <see cref="OverlayRegistry"/>.</summary>
public sealed class OverlayPowerPlans : IPowerPlans
{
    private sealed class Plan(string name, Guid? realSource)
    {
        public string Name { get; } = name;
        public Guid? RealSource { get; } = realSource;
        public Dictionary<PowerSettingId, uint> Values { get; init; } = [];
    }

    private readonly IPowerPlans? _inner;
    private readonly Dictionary<Guid, Plan> _plans = [];
    private Guid _active;

    public OverlayPowerPlans(IPowerPlans inner)
    {
        _inner = inner;
        _active = inner.GetActive();
        foreach (var plan in inner.List()) _plans[plan.Id] = new Plan(plan.Name, plan.Id);
    }

    /// <summary>Invented plans for tests.</summary>
    public OverlayPowerPlans(Guid active, IEnumerable<(PowerPlan Plan, Dictionary<PowerSettingId, uint> Values)> plans)
    {
        _active = active;
        foreach (var (plan, values) in plans) _plans[plan.Id] = new Plan(plan.Name, null) { Values = values };
    }

    public Guid GetActive() => _active;
    public IReadOnlyList<PowerPlan> List() => [.. _plans.Select(p => new PowerPlan(p.Key, p.Value.Name))];

    public uint? ReadAc(Guid plan, PowerSettingId setting)
    {
        var p = Find(plan);
        if (p.Values.TryGetValue(setting, out var value)) return value;
        return p.RealSource is { } real ? _inner?.ReadAc(real, setting) : null;
    }

    public uint? ReadDc(Guid plan, PowerSettingId setting) => Find(plan).RealSource is { } real ? _inner?.ReadDc(real, setting) : null;
    public void WriteAc(Guid plan, PowerSettingId setting, uint value) => Find(plan).Values[setting] = value;

    public void Duplicate(Guid source, Guid destination, string name, string description)
    {
        var from = Find(source);
        _plans[destination] = new Plan(name, from.RealSource) { Values = new(from.Values) };
    }

    public void Activate(Guid plan) { Find(plan); _active = plan; }

    public void Delete(Guid plan)
    {
        if (plan == _active) throw new InvalidOperationException("The active power plan cannot be deleted.");
        _plans.Remove(plan);
    }

    private Plan Find(Guid id) => _plans.TryGetValue(id, out var plan) ? plan : throw new InvalidOperationException($"No power plan {id}.");
}
