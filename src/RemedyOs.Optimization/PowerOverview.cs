using RemedyOs.Core;

namespace RemedyOs.Optimization;

public sealed record PowerRow(string Name, string PluggedIn, string OnBattery);

/// <summary>What the active power plan really says, for both the charger and the battery. RemedyOs only ever changes the first.</summary>
public static class PowerOverview
{
    private static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static string Percent(uint v) => $"{v} %";

    private static readonly (string Name, Guid Group, Guid Setting, Func<uint, string> Show)[] Settings =
    [
        ("Slowest processor state", Processor, new("893dee8e-2bef-41e0-89c6-b55d0929964c"), Percent),
        ("Fastest processor state", Processor, new("bc5038f7-23e0-4960-96da-33abaf5935ec"), Percent),
        ("Cores that always stay awake", Processor, new("0cc5b647-c1df-4637-891a-dec35c318583"), Percent),
        ("Fast P-cores that always stay awake", Processor, new("0cc5b647-c1df-4637-891a-dec35c318584"), Percent),
        ("Boost", Processor, new("be337238-0d82-4146-a960-4f3749d470c7"), v => v switch { 0 => "Off", 1 => "On", 2 => "Aggressive", 3 => "Efficient", 4 => "Efficient aggressive", 5 => "Aggressive at guaranteed speed", 6 => "Efficient aggressive at guaranteed speed", _ => $"{v}" }),
        ("Speed or energy (0 = speed, 100 = energy)", Processor, new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863"), Percent),
        ("Power saving on the graphics card link", new("501a4d13-42af-4429-9fd1-a8218c268e20"), new("ee12f906-d277-404b-b6da-e5fa1a576df5"), v => v switch { 0 => "Off", 1 => "Moderate", 2 => "Maximum", _ => $"{v}" }),
    ];

    /// <summary>Settings this PC does not have are left out.</summary>
    public static IReadOnlyList<PowerRow> Read(IPowerPlans plans)
    {
        var active = plans.GetActive();
        return [.. Settings.Select(s => (s.Name, s.Show, Ac: plans.ReadAc(active, new(s.Group, s.Setting)), Dc: plans.ReadDc(active, new(s.Group, s.Setting)))).Where(s => s.Ac is not null || s.Dc is not null)
            .Select(s => new PowerRow(s.Name, s.Ac is { } ac ? s.Show(ac) : "not set", s.Dc is { } dc ? s.Show(dc) : "not set"))];
    }
}
