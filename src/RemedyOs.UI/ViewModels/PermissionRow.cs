using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed record PermissionRow(AppPermission Permission)
{
    public string Name => Permission.Name;
    public string Settings => Permission.Settings;
    public string OpenLabel => $"Open the settings for {Name}";
    public string State => Permission.State;
    public string Detail
    {
        get
        {
            var allowed = Permission.Apps.Count(a => a.IsAllowed);
            var apps = Permission.Apps.Count == 0 ? "No app has asked for it yet." : $"{allowed} of {Permission.Apps.Count} app{(Permission.Apps.Count == 1 ? "" : "s")} may use it.";
            return Permission.Last is { } last ? $"{apps} {(last.InUseNow ? $"{last.App} uses it now." : $"Last used by {last.App} on {last.LastUsed:g}.")}" : apps;
        }
    }

    /// <summary>Every use Windows wrote down, newest first.</summary>
    public string? AllUses => Permission.Apps.Where(a => a.LastUsed is not null).OrderByDescending(a => a.LastUsed).Take(12).Select(a => $"{a.App}: {a.LastUsed:g}").ToList() is { Count: > 0 } lines ? string.Join(Environment.NewLine, lines) : null;
}
