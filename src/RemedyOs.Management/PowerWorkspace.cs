using RemedyOs.Core;

namespace RemedyOs.Management;

/// <summary>What RemedyOs knows about a power setting that people have a reason to change.</summary>
/// <param name="Cost">What it costs, in both directions. Most of these settings trade speed for heat and battery time.</param>
public sealed record PowerNote(string Area, string Name, string Text, string Cost)
{
    /// <summary>Windows counts in seconds, people in minutes. Zero means never.</summary>
    public bool IsMinutes { get; init; }
    /// <summary>What zero means, when it is not a number like the others.</summary>
    public string? Zero { get; init; }
    /// <summary>What has to be accepted with an extra tick before a value is set, or null.</summary>
    public Func<uint, string?> Risk { get; init; } = _ => null;
}

/// <summary>One setting of a plan, with the values of a second plan next to it when there is one to compare with.</summary>
/// <param name="NoEffect">Why it does nothing on this PC, or null.</param>
/// <param name="Protected">Why RemedyOs does not change it, or null.</param>
public sealed record PowerSettingRow(PowerSettingInfo Info, PowerNote? Note, uint? Ac, uint? Dc, uint? OtherAc, uint? OtherDc, string? NoEffect, string? Protected)
{
    public string Name => Note?.Name ?? Info.Name;
    public string Area => Note?.Area ?? Info.Group;
    public bool IsDifferent => Ac != OtherAc || Dc != OtherDc;
    public string Show(uint? value) => PowerWorkspace.Show(Info, Note, value);
}

/// <summary>Everything the power page and the command line show. Only reads. Changes go through the item engine.</summary>
public static class PowerWorkspace
{
    private const string Speed = "Speed of the processor", Cores = "Cores", Devices = "Graphics card link, USB and drives", Rest = "Screen and sleep";
    private static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");

    private const string FastCores = " (fast cores)", SmallCores = " (efficient cores)";
    private static readonly PowerNote
        Minimum = new(Speed, "Slowest processor state", "How far the processor may slow down when there is little to do.", "Higher means more heat and a louder fan while nothing happens. Processors change speed within thousandths of a second, so a high value rarely makes anything faster.")
        { Risk = v => v >= 90 ? "The processor then hardly ever slows down. It gets hotter, and may boost less because of that." : null },
        Maximum = new(Speed, "Fastest processor state", "The highest speed the processor may use. 100 % is no limit.", "Lower means cooler and quieter, and slower. On many PCs already 99 % switches boost off.")
        { Risk = v => v < 100 ? "The processor gets slower, and many stop boosting at all." : null },
        Preference = new(Speed, "Speed or energy", "A hint for processors that choose their speed themselves: 0 % is for speed, 100 % for energy.", "Lower reacts faster and gets warmer. Higher gives more time on battery."),
        Frequency = new(Speed, "Highest clock", "A limit in MHz. 0 is no limit.", "A limit keeps the processor cool, and slows it down.") { Zero = "no limit", Risk = v => v is > 0 and < 2000 ? "This is a very low limit. Everything gets slow." : null },
        Awake = new(Cores, "Cores that always stay awake", "How many cores Windows never puts to sleep, in percent.", "More awake cores react a little faster to sudden work. Sleeping cores leave the others more power for boost, so on many PCs the default is the fastest."),
        MayWake = new(Cores, "Cores that may be awake", "The most cores Windows may use at the same time, in percent.", "Less than 100 % takes cores away from programs that could use them.") { Risk = v => v < 100 ? "Programs can then use fewer cores than the processor has." : null };

    private static readonly Dictionary<Guid, PowerNote> Notes = new()
    {
        [new("893dee8e-2bef-41e0-89c6-b55d0929964c")] = Minimum, [new("893dee8e-2bef-41e0-89c6-b55d0929964d")] = Minimum,
        [new("bc5038f7-23e0-4960-96da-33abaf5935ec")] = Maximum, [new("bc5038f7-23e0-4960-96da-33abaf5935ed")] = Maximum,
        [new("be337238-0d82-4146-a960-4f3749d470c7")] = new(Speed, "Boost", "Whether, and how eagerly, the processor goes above its base speed.", "Boost gives most of the speed in games. Switched off, laptops get much cooler and quieter, and games lose frames.") { Risk = v => v == 0 ? "Without boost the processor stays at its base speed. Most games get slower." : null },
        [new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863")] = Preference, [new("36687f9e-e3a5-4dbf-b1dc-15eb381c6864")] = Preference,
        [new("8baa4a8a-14c6-4451-8e8b-14bdbd197537")] = new(Speed, "Processor chooses its speed itself", "Newer processors can change speed without asking Windows, which is faster.", "Leave it on. Switched off, Windows decides, and \"Speed or energy\" does nothing.") { Risk = v => v == 0 ? "Windows then sets the speed, which reacts more slowly." : null },
        [new("75b0ae3f-bce0-45a7-8c89-c9611c25e100")] = Frequency, [new("75b0ae3f-bce0-45a7-8c89-c9611c25e101")] = Frequency,
        [new("0cc5b647-c1df-4637-891a-dec35c318583")] = Awake, [new("0cc5b647-c1df-4637-891a-dec35c318584")] = Awake,
        [new("ea062031-0e34-4ff1-9b6d-eb1059334028")] = MayWake, [new("ea062031-0e34-4ff1-9b6d-eb1059334029")] = MayWake,
        [new("93b8b6dc-0698-4d1c-9ee4-0644e900c85d")] = new(Cores, "Which cores get long work", "On processors with fast and efficient cores: where programs run that work for a while.", "\"Automatic\" lets Windows and the processor decide together, which suits nearly every PC."),
        [new("bae08b81-2d5e-4688-ad6a-13243356654b")] = new(Cores, "Which cores get short work", "The same for work that is over quickly.", "\"Automatic\" suits nearly every PC."),
        [new("5d76a2ca-e8c0-402f-a133-2158492d58ad")] = new(Cores, "Processor may rest", "Between two pieces of work the processor rests, even for a few millionths of a second.", "Without rest the processor shows 100 % load all the time, gets hot, and boosts less. RemedyOS advises against it.") { Risk = v => v == 1 ? "The processor then never rests. It gets hot, uses much more power, and games often get slower." : null },
        [new("ee12f906-d277-404b-b6da-e5fa1a576df5")] = new(Devices, "Power saving on the graphics card link", "Lets the link to the graphics card and to fast SSDs sleep while it is not in use.", "Off avoids the moment it takes to wake up, and costs a few watts. On battery that is felt."),
        [new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226")] = new(Devices, "USB devices may sleep", "Lets Windows switch off single USB devices that are not in use.", "Microsoft advises to leave it on. Switch it off only when a mouse, headset or controller drops out."),
        [new("d4e98f31-5ffe-4ce1-be31-1b38b384c009")] = new(Devices, "Power saving on USB 3 links", "Lets the link to USB 3 devices sleep.", "Off can help with a device that drops out. On saves a little power."),
        [new("12bbebe6-58d6-4636-95bb-3217ef867c1a")] = new(Devices, "Power saving of Wi-Fi", "How often the Wi-Fi card sleeps between packets.", "Less sleep gives a steadier delay and costs battery time."),
        [new("6738e2c4-e8a5-4a42-b16a-e040e769756e")] = new(Devices, "Hard disks stop after", "Minutes without use after which hard disks stop turning. SSDs have nothing that turns.", "Starting again takes some seconds, in which programs wait.") { IsMinutes = true },
        [new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e")] = new(Rest, "Screen goes off after", "Minutes without a key or the mouse.", "A short time saves the most battery of all settings here.") { IsMinutes = true },
        [new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da")] = new(Rest, "PC sleeps after", "Minutes without a key or the mouse.", "Downloads stop while the PC sleeps.") { IsMinutes = true },
        [new("9d7815a6-7ee4-497e-8888-515a05f02364")] = new(Rest, "PC hibernates after", "Minutes of sleep after which the PC saves everything to the drive and switches off.", "Uses no power at all, and takes longer to come back.") { IsMinutes = true },
        [new("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d")] = new(Rest, "Programs may wake the PC", "Whether planned tasks may wake a sleeping PC.", "Without it, updates and backups wait until you use the PC again."),
        [new("5ca83367-6e45-459f-a27b-476b1d01c936")] = new(Rest, "When the lid is closed", "What a laptop does when you close it.", "\"Do nothing\" keeps it running and warm. Do not put it in a bag like that.") { Risk = v => v == 0 ? "A closed laptop that keeps running can overheat in a bag." : null },
        [new("7648efa3-dd9c-4e3e-b566-50f929386280")] = new(Rest, "When the power button is pressed", "A short press. Holding the button always switches the PC off.", "None."),
    };

    private static readonly string[] AreaOrder = [Speed, Cores, Devices, Rest];

    public static PowerNote? FindNote(Guid setting) => Notes.GetValueOrDefault(setting);

    /// <summary>A value in words. Zero minutes means never.</summary>
    public static string Show(PowerSettingInfo info, PowerNote? note, uint? value) => value == 0 && (note?.Zero ?? (note?.IsMinutes == true ? "never" : null)) is { } zero ? zero : value is { } v && note?.IsMinutes == true ? v % 60 == 0 ? $"{v / 60} min" : $"{v / 60.0:0.#} min" : info.Show(value);

    /// <summary>All settings of a plan: first those with an explanation, in a fixed order, then the others as Windows sorts them.</summary>
    public static IReadOnlyList<PowerSettingRow> Read(IPowerPlans plans, Guid plan, Guid? other, HardwareProfile pc)
    {
        var all = plans.Settings();
        var known = all.Select(s => s.Id.Setting).ToHashSet();
        var order = Notes.Keys.Select((id, i) => (id, i)).ToDictionary(p => p.id, p => p.i);
        return
        [
            .. all.Select(s =>
            {
                var note = FindNote(s.Id.Setting);
                var kind = CoreKind(s.Id, known);
                if (note is not null && pc.Cpu.EfficiencyCores > 0 && (kind == 1 || known.Contains(Next(s.Id.Setting, 1)) && s.Id.Subgroup == Processor)) note = note with { Name = note.Name + (kind == 1 ? FastCores : SmallCores) };
                return new PowerSettingRow(s, note, plans.ReadAc(plan, s.Id), plans.ReadDc(plan, s.Id), other is { } o ? plans.ReadAc(o, s.Id) : null, other is { } p ? plans.ReadDc(p, s.Id) : null, FindNoEffect(s.Id, kind, pc), PowerRules.FindProtected(s.Id.Setting));
            })
            .Where(r => r.Ac is not null || r.Dc is not null)
            .OrderBy(r => r.Note is null ? AreaOrder.Length : Array.IndexOf(AreaOrder, r.Area)).ThenBy(r => order.GetValueOrDefault(r.Info.Id.Setting, int.MaxValue)).ThenBy(r => r.Note is null ? r.Area : "", StringComparer.CurrentCulture),
        ];
    }

    /// <summary>
    /// Windows has some processor settings two or three times: for the efficient cores (0), the fast ones (1) and the
    /// fastest ones (2). The ids of such a family follow each other.
    /// </summary>
    private static int CoreKind(PowerSettingId id, HashSet<Guid> known) => id.Subgroup != Processor ? 0 : known.Contains(Next(id.Setting, -2)) && known.Contains(Next(id.Setting, -1)) ? 2 : known.Contains(Next(id.Setting, -1)) ? 1 : 0;

    private static Guid Next(Guid id, int step)
    {
        var bytes = id.ToByteArray();
        bytes[15] = (byte)(bytes[15] + step);
        return new(bytes);
    }

    private static readonly Guid HybridSleep = new("94ac6d29-73ce-41a6-809f-6363ba21b47e"), ClassicSleep = new("abfc2519-3608-4c2a-94ea-171b0ed546ab");
    /// <summary>What to know about plans on a PC with Modern Standby, or null.</summary>
    public static string? StandbyNote(HardwareProfile? pc) => pc?.Standby is { Modern: true } ? "This PC uses Modern Standby. Windows then shows only the Balanced plan itself, and the power mode in Windows Settings decides more than a plan does." : null;

    private static string? FindNoEffect(PowerSettingId id, int coreKind, HardwareProfile pc)
    {
        if (coreKind > 0 && pc.Cpu.EfficiencyCores == 0) return "This processor has one kind of core, so this does nothing.";
        if (id.Setting == new Guid("93b8b6dc-0698-4d1c-9ee4-0644e900c85d") || id.Setting == new Guid("bae08b81-2d5e-4688-ad6a-13243356654b")) return pc.Cpu.EfficiencyCores == 0 ? "This processor has one kind of core, so this does nothing." : null;
        if (id.Setting == new Guid("6738e2c4-e8a5-4a42-b16a-e040e769756e") && pc.Drives.Count > 0 && pc.Drives.All(d => d.Kind == "SSD")) return "This PC has only SSDs, so this does nothing.";
        if (id.Setting == new Guid("5ca83367-6e45-459f-a27b-476b1d01c936") && !pc.IsLaptop) return "This PC has no lid.";
        if (pc.Standby is not { } standby) return null;
        if (id.Setting == HybridSleep || id.Setting == ClassicSleep) return standby.Modern ? "This PC uses Modern Standby, which takes the place of this." : !standby.Classic ? "This PC cannot sleep in the classic way at the moment." : null;
        if (id.Setting == new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da") && !standby.Modern && !standby.Classic) return "Windows says that this PC cannot sleep at the moment. \"powercfg /a\" in a terminal shows why.";
        if (id.Setting == new Guid("9d7815a6-7ee4-497e-8888-515a05f02364") && !standby.Hibernation) return "Hibernation is switched off on this PC, so this does nothing.";
        return null;
    }

    public static ItemChange Change(Guid plan, PowerSettingRow row, bool battery, uint value) =>
        new(ItemKind.PowerSetting, PowerSettingHandler.Target(plan, row.Info.Id, battery), value.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{row.Name}, {(battery ? "on battery" : "plugged in")}");

    /// <summary>What to accept before these values are set. Null when nothing is risky, or when nothing changes.</summary>
    public static string? FindRisk(PowerSettingRow row, uint? ac, uint? dc) => row.Note is not { } note ? "Windows hides most of these settings, and few people know what they do. I know this one, and I can put it back."
        : new[] { ac != row.Ac ? ac : null, dc != row.Dc ? dc : null }.Select(v => v is { } value ? note.Risk(value) : null).FirstOrDefault(r => r is not null);

    /// <summary>The plan that belongs to the tweaks. Its copy is managed by the tweak engine and is not offered for deleting.</summary>
    public static bool CanRemove(IPowerPlans plans, Guid plan, Guid? managed) => plan != managed && plan != plans.GetActive() && plans.IsOurs(plan);
}
