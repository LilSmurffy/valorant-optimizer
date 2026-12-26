using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RemedyOs.Core;

public sealed record PowerSettingId(Guid Subgroup, Guid Setting);

public sealed record PowerPlan(Guid Id, string Name);

/// <summary>One power setting as Windows describes it, in the language of Windows.</summary>
/// <param name="Choices">The possible values with their names. Empty for settings that are a number.</param>
/// <param name="IsHidden">Not shown in the Control Panel.</param>
public sealed record PowerSettingInfo(PowerSettingId Id, string Group, string Name, string Description, string Unit, uint Minimum, uint Maximum, uint Step, IReadOnlyList<PowerChoice> Choices, bool IsHidden)
{
    public string Show(uint? value) => value is not { } v ? "not set" : Choices.FirstOrDefault(c => c.Value == v)?.Name ?? (Unit.Length == 0 ? $"{v}" : $"{v} {Unit}");
    public bool Accepts(uint value) => Choices.Count > 0 ? Choices.Any(c => c.Value == value) : value >= Minimum && value <= Maximum && (Step <= 1 || (value - Minimum) % Step == 0 || value == Maximum);
}

public sealed record PowerChoice(uint Value, string Name);

public interface IPowerPlans
{
    Guid GetActive();
    IReadOnlyList<PowerPlan> List();
    /// <summary>Plugged-in value, or null when this Windows version does not have the setting.</summary>
    uint? ReadAc(Guid plan, PowerSettingId setting);
    /// <summary>On-battery value, or null when this Windows version does not have the setting.</summary>
    uint? ReadDc(Guid plan, PowerSettingId setting);
    void WriteAc(Guid plan, PowerSettingId setting, uint value);
    void WriteDc(Guid plan, PowerSettingId setting, uint value);
    /// <summary>Every power setting this PC has, with names, limits and possible values.</summary>
    IReadOnlyList<PowerSettingInfo> Settings();
    /// <summary>The text under the name of a plan. Tells whose copy it is.</summary>
    string? ReadDescription(Guid plan);
    void Rename(Guid plan, string name);
    /// <summary>Copies a plan to an id chosen by the caller, so the id can be saved before the copy exists.</summary>
    void Duplicate(Guid source, Guid destination, string name, string description);
    void Activate(Guid plan);
    void Delete(Guid plan);
}

public static class PowerPlanExtensions
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    /// <summary>At the end of the description of every plan RemedyOs makes. Only such plans are ever deleted.</summary>
    public const string MadeByUs = "made by RemedyOs";

    public static bool IsOurs(this IPowerPlans plans, Guid id) => plans.ReadDescription(id)?.EndsWith(MadeByUs, StringComparison.Ordinal) == true;

    public static uint? Read(this IPowerPlans plans, Guid plan, PowerSettingId setting, bool onBattery) => onBattery ? plans.ReadDc(plan, setting) : plans.ReadAc(plan, setting);
    public static void Write(this IPowerPlans plans, Guid plan, PowerSettingId setting, bool onBattery, uint value)
    {
        if (onBattery) plans.WriteDc(plan, setting, value); else plans.WriteAc(plan, setting, value);
    }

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

    private delegate uint TextReader(byte[]? buffer, ref uint size);

    private static string? ReadText(TextReader read)
    {
        uint size = 0;
        if (read(null, ref size) is not (0 or ErrorMoreData) || size == 0) return null;
        var buffer = new byte[size];
        return read(buffer, ref size) == 0 ? System.Text.Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0') : null;
    }

    private static string ReadName(Guid plan) => ReadText((byte[]? b, ref uint s) => PowerReadFriendlyName(0, plan, 0, 0, b, ref s)) ?? plan.ToString();
    public string? ReadDescription(Guid plan) => ReadText((byte[]? b, ref uint s) => PowerReadDescription(0, plan, 0, 0, b, ref s));

    // ---------- What Windows says about each setting ----------

    private static readonly Guid NoSubgroup = new("fea3413e-7e05-4911-9a71-700331f1c294");
    private IReadOnlyList<PowerSettingInfo>? _settings;

    public IReadOnlyList<PowerSettingInfo> Settings() => _settings ??= ReadSettings();   // they do not change while the program runs

    private static List<PowerSettingInfo> ReadSettings()
    {
        const uint accessSubgroup = 17, accessSetting = 18, hidden = 1;
        var list = new List<PowerSettingInfo>();
        foreach (var group in Enumerate(null, accessSubgroup).Prepend(NoSubgroup))
        {
            var g = group;
            var groupName = g == NoSubgroup ? "General" : ReadText((byte[]? b, ref uint s) => PowerReadFriendlyNameOf(0, 0, g, 0, b, ref s)) ?? g.ToString();
            foreach (var setting in Enumerate(g, accessSetting))
            {
                var one = setting;
                if (ReadText((byte[]? b, ref uint s) => PowerReadFriendlyNameOf(0, 0, g, one, b, ref s)) is not { Length: > 0 } name) continue;
                var choices = new List<PowerChoice>();
                var isNumber = PowerIsSettingRangeDefined(g, one);   // for these Windows would answer the questions below with the name of the setting
                for (uint i = 0; i < 64 && !isNumber; i++)
                {
                    var index = i;
                    if (ReadText((byte[]? b, ref uint s) => PowerReadPossibleFriendlyName(0, g, one, index, b, ref s)) is not { } label) break;
                    var raw = new byte[4];
                    uint size = 4;
                    if (PowerReadPossibleValue(0, g, one, out _, index, raw, ref size) != 0 || size != 4) break;
                    choices.Add(new(BitConverter.ToUInt32(raw), label));
                }
                if (!isNumber && choices.Count == 0) continue;   // neither a number nor a choice, so there is nothing to offer
                if (PowerReadValueMin(0, g, one, out var min) != 0) min = 0;
                if (PowerReadValueMax(0, g, one, out var max) != 0) max = uint.MaxValue;
                if (PowerReadValueIncrement(0, g, one, out var step) != 0) step = 1;
                list.Add(new(new(g, one), groupName, name, ReadText((byte[]? b, ref uint s) => PowerReadDescriptionOf(0, 0, g, one, b, ref s)) ?? "",
                    choices.Count > 0 ? "" : ReadText((byte[]? b, ref uint s) => PowerReadValueUnitsSpecifier(0, g, one, b, ref s)) ?? "", min, max, Math.Max(1, step), choices,
                    (PowerReadSettingAttributes(g, one) & hidden) != 0));
            }
        }
        return list;
    }

    private static List<Guid> Enumerate(Guid? subgroup, uint access)
    {
        var list = new List<Guid>();
        for (uint i = 0; ; i++)
        {
            var id = Guid.Empty;
            uint size = 16;
            var code = subgroup is { } g ? PowerEnumerateIn(0, 0, g, access, i, ref id, ref size) : PowerEnumerate(0, 0, 0, access, i, ref id, ref size);
            if (code != 0) return list;   // the end, or a group without settings
            list.Add(id);
        }
    }

    public uint? ReadAc(Guid plan, PowerSettingId setting) =>
        PowerReadACValueIndex(0, plan, setting.Subgroup, setting.Setting, out var value) == 0 ? value : null;

    public uint? ReadDc(Guid plan, PowerSettingId setting) =>
        PowerReadDCValueIndex(0, plan, setting.Subgroup, setting.Setting, out var value) == 0 ? value : null;

    public void WriteAc(Guid plan, PowerSettingId setting, uint value) =>
        Check(PowerWriteACValueIndex(0, plan, setting.Subgroup, setting.Setting, value), "change a power setting");

    public void WriteDc(Guid plan, PowerSettingId setting, uint value) =>
        Check(PowerWriteDCValueIndex(0, plan, setting.Subgroup, setting.Setting, value), "change a power setting");

    public void Rename(Guid plan, string name) => Check(PowerWriteFriendlyName(0, plan, 0, 0, name + "\0", (uint)(name.Length + 1) * 2), "name the power plan");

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
        Rename(destination, name);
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
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(nint root, in Guid scheme, in Guid subgroup, in Guid setting, uint value);
    [DllImport("powrprof.dll", EntryPoint = "PowerEnumerate")] private static extern uint PowerEnumerateIn(nint root, nint scheme, in Guid subgroup, uint access, uint index, ref Guid buffer, ref uint size);
    [DllImport("powrprof.dll", EntryPoint = "PowerReadFriendlyName")] private static extern uint PowerReadFriendlyNameOf(nint root, nint scheme, in Guid subgroup, nint setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll", EntryPoint = "PowerReadFriendlyName")] private static extern uint PowerReadFriendlyNameOf(nint root, nint scheme, in Guid subgroup, in Guid setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDescription(nint root, in Guid scheme, nint subgroup, nint setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll", EntryPoint = "PowerReadDescription")] private static extern uint PowerReadDescriptionOf(nint root, nint scheme, in Guid subgroup, in Guid setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll")] private static extern uint PowerReadPossibleFriendlyName(nint root, in Guid subgroup, in Guid setting, uint index, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll")] private static extern uint PowerReadPossibleValue(nint root, in Guid subgroup, in Guid setting, out uint type, uint index, byte[] buffer, ref uint size);
    [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool PowerIsSettingRangeDefined(in Guid subgroup, in Guid setting);
    [DllImport("powrprof.dll")] private static extern uint PowerReadValueMin(nint root, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadValueMax(nint root, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadValueIncrement(nint root, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadValueUnitsSpecifier(nint root, in Guid subgroup, in Guid setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll")] private static extern uint PowerReadSettingAttributes(in Guid subgroup, in Guid setting);
    [DllImport("powrprof.dll")] private static extern uint PowerReadFriendlyName(nint root, in Guid scheme, nint subgroup, nint setting, byte[]? buffer, ref uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] private static extern uint PowerWriteFriendlyName(nint root, in Guid scheme, nint subgroup, nint setting, string name, uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] private static extern uint PowerWriteDescription(nint root, in Guid scheme, nint subgroup, nint setting, string text, uint size);
}

/// <summary>Real plans for reading, memory for writing. See <see cref="OverlayRegistry"/>.</summary>
public sealed class OverlayPowerPlans : IPowerPlans
{
    private sealed class Plan(string name, Guid? realSource)
    {
        public string Name { get; set; } = name;
        public Guid? RealSource { get; } = realSource;
        public string? Description { get; init; }
        public Dictionary<PowerSettingId, uint> Values { get; init; } = [];
        public Dictionary<PowerSettingId, uint> Battery { get; init; } = [];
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
        foreach (var (plan, values) in plans) _plans[plan.Id] = new Plan(plan.Name, null) { Values = values, Battery = new(values) };
    }

    /// <summary>Invented settings for tests.</summary>
    public IReadOnlyList<PowerSettingInfo> Known { get; init; } = [];

    public Guid GetActive() => _active;
    public IReadOnlyList<PowerPlan> List() => [.. _plans.Select(p => new PowerPlan(p.Key, p.Value.Name))];

    public uint? ReadAc(Guid plan, PowerSettingId setting)
    {
        var p = Find(plan);
        if (p.Values.TryGetValue(setting, out var value)) return value;
        return p.RealSource is { } real ? _inner?.ReadAc(real, setting) : null;
    }

    public uint? ReadDc(Guid plan, PowerSettingId setting)
    {
        var p = Find(plan);
        if (p.Battery.TryGetValue(setting, out var value)) return value;
        return p.RealSource is { } real ? _inner?.ReadDc(real, setting) : null;
    }

    public void WriteAc(Guid plan, PowerSettingId setting, uint value) => Find(plan).Values[setting] = value;
    public void WriteDc(Guid plan, PowerSettingId setting, uint value) => Find(plan).Battery[setting] = value;
    public IReadOnlyList<PowerSettingInfo> Settings() => _inner?.Settings() ?? Known;
    public string? ReadDescription(Guid plan) => _plans.TryGetValue(plan, out var p) ? p.Description ?? (p.RealSource == plan ? _inner?.ReadDescription(plan) : null) : null;
    public void Rename(Guid plan, string name) => Find(plan).Name = name;

    public void Duplicate(Guid source, Guid destination, string name, string description)
    {
        var from = Find(source);
        _plans[destination] = new Plan(name, from.RealSource) { Values = new(from.Values), Battery = new(from.Battery), Description = description };
    }

    public void Activate(Guid plan) { Find(plan); _active = plan; }

    public void Delete(Guid plan)
    {
        if (plan == _active) throw new InvalidOperationException("The active power plan cannot be deleted.");
        _plans.Remove(plan);
    }

    private Plan Find(Guid id) => _plans.TryGetValue(id, out var plan) ? plan : throw new InvalidOperationException($"No power plan {id}.");
}
