using System.Globalization;
using System.Text.RegularExpressions;
using RemedyOs.Core;

namespace RemedyOs.Management;

/// <summary>What RemedyOs never changes in a power plan, although Windows would let it.</summary>
public static class PowerRules
{
    private static readonly Dictionary<Guid, string> Protected = new()
    {
        [new("637ea02f-bbcb-4015-8e2c-a1c7b9c0b546")] = "what happens when the battery is almost empty. Without it you lose your work",
        [new("9a66d8d7-4ff7-4ef9-b5a2-5a326ca2a469")] = "the level at which the battery counts as almost empty. Without it you lose your work",
        [new("94d3a615-a899-4ac5-ae2b-e4d8f634367f")] = "how Windows cools the processor",
        [new("3b04d4fd-1cc7-4f23-ab1c-d1337819c4bb")] = "the way the processor protects itself from heat",
        [new("0e796bdb-100d-47d6-a2d5-f7d2daa51f51")] = "whether Windows asks for your password after sleep. That protects your files",
    };

    public static string? FindProtected(Guid setting) => Protected.GetValueOrDefault(setting);
}

/// <summary>One value of one setting in one plan, for the charger or for the battery. Target "plan/group/setting/ac", state a whole number.</summary>
public sealed class PowerSettingHandler(IPowerPlans power) : IItemHandler
{
    public static string Target(Guid plan, PowerSettingId setting, bool battery) => $"{plan}/{setting.Subgroup}/{setting.Setting}/{(battery ? "dc" : "ac")}";

    public static bool TryParse(string target, out Guid plan, out PowerSettingId setting, out bool battery)
    {
        (plan, setting, battery) = (default, new(default, default), false);
        if (target.Split('/') is not [var p, var g, var s, "ac" or "dc"] || !Guid.TryParseExact(p, "D", out plan) || !Guid.TryParseExact(g, "D", out var group) || !Guid.TryParseExact(s, "D", out var one)) return false;
        (setting, battery) = (new(group, one), target.EndsWith("/dc", StringComparison.Ordinal));
        return true;
    }

    public SettingScope ScopeOf(string target) => SettingScope.Machine;
    public bool IsGone(string target) => TryParse(target, out var plan, out _, out _) && !power.Exists(plan);

    public string? Read(string target)
    {
        if (!TryParse(target, out var plan, out var setting, out var battery) || !power.Exists(plan)) return null;
        return (battery ? power.ReadDc(plan, setting) : power.ReadAc(plan, setting))?.ToString(CultureInfo.InvariantCulture);
    }

    public string? Refuse(string target, string? value)
    {
        if (!TryParse(target, out var plan, out var setting, out _)) return "This is not a power setting.";
        if (!power.Exists(plan)) return "This power plan is not there any more.";
        if (PowerRules.FindProtected(setting.Setting) is { } area) return $"RemedyOS does not change {area}.";
        if (power.Settings().FirstOrDefault(s => s.Id == setting) is not { } info) return "This PC does not have this power setting.";
        return !uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || !info.Accepts(number)
            ? $"'{value}' is not possible for \"{info.Name}\"{(info.Choices.Count == 0 ? $". It goes from {info.Minimum} to {info.Maximum}" : "")}." : null;
    }

    public WriteResult Write(string target, string? value)
    {
        if (!TryParse(target, out var plan, out var setting, out var battery)) throw new ArgumentException("This is not a power setting.", nameof(target));
        var number = uint.Parse(value!, NumberStyles.None, CultureInfo.InvariantCulture);
        if (battery) power.WriteDc(plan, setting, number); else power.WriteAc(plan, setting, number);
        if (power.GetActive() == plan) power.Activate(plan);   // Windows only looks at a changed plan again when it is chosen
        return WriteResult.Done;
    }
}

/// <summary>A copy of a power plan. Target "new plan/plan it is copied from", state the name. Only copies made by RemedyOs can be removed.</summary>
public sealed partial class PowerPlanHandler(IPowerPlans power) : IItemHandler
{
    public static string Target(Guid copy, Guid source) => $"{copy}/{source}";
    private static bool TryParse(string target, out Guid copy, out Guid source)
    {
        (copy, source) = (default, default);
        return target.Split('/') is [var c, var s] && Guid.TryParseExact(c, "D", out copy) && Guid.TryParseExact(s, "D", out source);
    }

    public SettingScope ScopeOf(string target) => SettingScope.Machine;
    public string? Read(string target) => TryParse(target, out var copy, out _) ? power.List().FirstOrDefault(p => p.Id == copy)?.Name : null;

    public string? Refuse(string target, string? value)
    {
        if (!TryParse(target, out var copy, out var source)) return "This is not a power plan.";
        if (value is not null) return !Name().IsMatch(value) ? "This name is not possible." : power.Exists(copy) && !power.IsOurs(copy) ? "RemedyOS only renames plans that it made." : !power.Exists(copy) && !power.Exists(source) ? "The plan to copy is not there." : null;
        if (!power.Exists(copy)) return null;
        return !power.IsOurs(copy) ? "RemedyOS only removes plans that it made." : power.GetActive() == copy ? "This plan is in use. Choose another one first." : null;
    }

    public WriteResult Write(string target, string? value)
    {
        TryParse(target, out var copy, out var source);
        if (value is null) { if (power.Exists(copy)) power.Delete(copy); }
        else if (power.Exists(copy)) power.Rename(copy, value);
        else power.Duplicate(source, copy, value, $"Copy of {power.NameOf(source)}, {PowerPlanExtensions.MadeByUs}");
        return WriteResult.Done;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} _.()+-]{0,59}\z")] public static partial Regex Name();
}

/// <summary>Which power plan is in use. Windows lets every user choose, so this needs no administrator rights.</summary>
public sealed class ActivePlanHandler(IPowerPlans power) : IItemHandler
{
    public const string Target = "active";

    public SettingScope ScopeOf(string target) => SettingScope.User;
    public string? Read(string target) => target == Target ? power.GetActive().ToString() : null;
    public string? Refuse(string target, string? value) => target != Target ? "This is not a setting." : !Guid.TryParseExact(value, "D", out var plan) || !power.Exists(plan) ? "This power plan is not there any more." : null;
    public WriteResult Write(string target, string? value) { power.Activate(Guid.ParseExact(value!, "D")); return WriteResult.Done; }
}
