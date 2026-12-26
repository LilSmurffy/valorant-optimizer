using System.Diagnostics;
using Microsoft.UI.Xaml;
using RemedyOs.Management;
using RemedyOs.UI.Pages;
using Switch = RemedyOs.Management.Switch;

namespace RemedyOs.UI.ViewModels;

internal static class ListParts
{
    public static readonly ListFilter All = new("Show all", _ => true), Changed = new("Changed by RemedyOs", r => r.IsChanged), Open = new("Can be changed", r => r.CanChange), NotWindows = new("Not part of Windows", r => !r.IsFromWindows), On = new("Enabled", r => r.IsOn);

    public static string? Note(string? why, string? guidance = null) => why is not null ? $"Protected: belongs to {why}" : guidance;
    public static string Lines(params string?[] lines) => string.Join(Environment.NewLine, lines.Where(l => !string.IsNullOrWhiteSpace(l)));
    public static string When(DateTime? time) => time is { } t ? t.ToString("g") : "never";
    public static HashSet<ItemId> ChangedIds(AppState state) => [.. state.System.Manage.Items.Changed().Select(c => c.Id)];

    /// <summary>A button that gives every selected row the same state.</summary>
    public static ListAction Set(AppState state, string id, string label, string glyph, string value, Func<IReadOnlyList<ItemRow>, string> title, Func<IReadOnlyList<ItemRow>, string?>? risk = null, string footer = "") =>
        new(id, label, glyph, r => r.CanChange && r.State != value, async (page, rows) =>
            await Ui.ApplyItemsAsync(page, state, [.. rows.Select(r => new ItemChange(r.Item!.Kind, r.Item.Target, value, r.Name))], title(rows), risk?.Invoke(rows), footer));

    public static ListAction Restore(AppState state) => new("ListRestore", "Restore original", "\uE777", r => r.IsChanged, (page, rows) => Ui.RestoreItemsAsync(page, state, [.. rows.Select(r => r.Item!)]));

    public static string Count(IReadOnlyList<ItemRow> rows, string one, string many) => rows.Count == 1 ? $"1 {one}" : $"{rows.Count} {many}";
}

/// <summary>The lists of services, startup apps, tasks, apps and features. Each page keeps its list while the app runs.</summary>
public sealed class ListModels(AppState state)
{
    private readonly Dictionary<string, ItemListViewModel> _models = [];

    public ItemListViewModel For(string page) => _models.TryGetValue(page, out var model) ? model : _models[page] = new(state, page switch
    {
        "Startup" => [Startup(state)], "Services" => [Services(state)], "Tasks" => [Tasks(state)], "Features" => [Features(state)], "Apps" => Apps(state), _ => throw new ArgumentOutOfRangeException(nameof(page)),
    });

    private static string? RiskOfDisabling(IReadOnlyList<ItemRow> rows) => rows.Any(r => r.IsFromWindows || r.HasNote)
        ? "Some of these are part of Windows or needed by something else. I accept that a feature may stop working until I restore them." : null;

    private static ListSource Startup(AppState state) =>
            new("Startup", "Startup apps", "Programs that start when you sign in. Switching one off changes nothing else about it, and works the same way as in Task Manager.", () =>
            {
                var changed = ListParts.ChangedIds(state);
                return [.. state.System.Manage.Startup.List().Select(s => new ItemRow(s.Target, s.Name, s.Source, s.IsEnabled ? Switch.On : Switch.Off, ListParts.Lines(s.Command, $"Kept in: {s.Source}"))
                { Item = new(ItemKind.Startup, s.Target), IsChanged = changed.Contains(new(ItemKind.Startup, s.Target)), IsOn = s.IsEnabled, CanChange = s.Protected is null, Note = ListParts.Note(s.Protected) })];
            },
            [ListParts.All, ListParts.On, ListParts.Changed],
            [
                ListParts.Set(state, "ListOff", "Switch off", "\uE711", Switch.Off, r => $"Stop {ListParts.Count(r, "program", "programs")} from starting by itself?"),
                ListParts.Set(state, "ListOn", "Switch on", "\uE73E", Switch.On, r => $"Let {ListParts.Count(r, "program", "programs")} start when you sign in?"),
                ListParts.Restore(state),
            ]);

    private static ListSource Services(AppState state)
    {
        var items = state.System.Manage.Items;
        return new("Services", "Services", "Fewer services do not make a PC faster by themselves: idle ones use no processor time. Change one when you know that you do not need it.", () =>
            {
                var changed = ListParts.ChangedIds(state);
                var memory = MemoryByProcess();
                var services = ServiceHandler.List();
                var sharing = services.Where(s => s.ProcessId > 0).CountBy(s => s.ProcessId).ToDictionary();
                return [.. services.Select(s =>
                {
                    var now = items.Current(ItemKind.Service, s.Name, s.StartType);
                    var use = memory.TryGetValue(s.ProcessId, out var bytes) && s.ProcessId > 0 ? $", {bytes >> 20} MB{(sharing[s.ProcessId] > 1 ? $" shared with {sharing[s.ProcessId] - 1} more" : "")}" : "";
                    return new ItemRow(s.Name, s.DisplayName, $"{(s.IsRunning ? "Running" : "Stopped")}{use}  ·  {(s.IsPartOfWindows ? "part of Windows" : "from another company")}", now,
                        ListParts.Lines(s.Description, $"Service name: {s.Name}", s.NeededBy.Count > 0 ? $"Needed by: {string.Join(", ", s.NeededBy)}" : "No other service needs it."))
                    {
                        Item = new(ItemKind.Service, s.Name), CanChange = s.Protected is null, IsFromWindows = s.IsPartOfWindows, IsOn = s.IsRunning, IsChanged = changed.Contains(new(ItemKind.Service, s.Name)),
                        Note = ListParts.Note(s.Protected, s.Guidance ?? (s.NeededBy.Count > 0 ? $"{s.NeededBy.Count} other{(s.NeededBy.Count == 1 ? " needs" : "s need")} it" : null)),
                    };
                })];
            },
            [ListParts.All, ListParts.Open, ListParts.NotWindows, new("Running", r => r.IsOn), ListParts.Changed],
            [
                ListParts.Set(state, "ListManual", "Start when needed", "\uE768", ServiceHandler.Manual, r => $"Start {ListParts.Count(r, "service", "services")} only when needed?", footer: "Works from the next start of Windows. A service that runs now keeps running."),
                ListParts.Set(state, "ListOff", "Disable", "\uE711", ServiceHandler.Disabled, r => $"Disable {ListParts.Count(r, "service", "services")}?", RiskOfDisabling, "Works from the next start of Windows. Whatever needs a disabled service cannot start it."),
                ListParts.Set(state, "ListOn", "Start with Windows", "\uE73E", ServiceHandler.Automatic, r => $"Start {ListParts.Count(r, "service", "services")} with Windows?"),
                ListParts.Set(state, "ListDelayed", "Start with Windows, later", "\uE823", ServiceHandler.Delayed, r => $"Start {ListParts.Count(r, "service", "services")} a little after Windows?"),
                ListParts.Restore(state),
            ]);
    }

    private static ListSource Tasks(AppState state)
    {
        var items = state.System.Manage.Items;
        return new("Tasks", "Scheduled tasks", "Things Windows and programs do at certain times. Most Windows tasks run only while the PC is idle.", () =>
            {
                var changed = ListParts.ChangedIds(state);
                return [.. TaskHandler.List().Select(t =>
                {
                    var now = items.Current(ItemKind.Task, t.Path, t.IsEnabled ? Switch.On : Switch.Off);
                    return new ItemRow(t.Path, t.Name, $"Last run: {ListParts.When(t.LastRun)}  ·  {(t.AtSignInOrStart ? "runs when you sign in or start the PC" : $"next run: {ListParts.When(t.NextRun)}")}", now,
                        ListParts.Lines(t.Description, $"Path: {t.Path}", string.IsNullOrWhiteSpace(t.Author) ? null : $"Made by: {t.Author}"))
                    {
                        Item = new(ItemKind.Task, t.Path), CanChange = t.Protected is null, IsFromWindows = t.IsPartOfWindows, IsOn = now == Switch.On, IsChanged = changed.Contains(new(ItemKind.Task, t.Path)), Note = ListParts.Note(t.Protected),
                    };
                })];
            },
            [ListParts.All, ListParts.Open, ListParts.NotWindows, ListParts.On, ListParts.Changed],
            [
                ListParts.Set(state, "ListOff", "Switch off", "\uE711", Switch.Off, r => $"Switch off {ListParts.Count(r, "task", "tasks")}?", RiskOfDisabling),
                ListParts.Set(state, "ListOn", "Switch on", "\uE73E", Switch.On, r => $"Switch on {ListParts.Count(r, "task", "tasks")}?"),
                ListParts.Restore(state),
            ]);
    }

    private static Dictionary<int, long> MemoryByProcess()
    {
        var list = new Dictionary<int, long>();
        foreach (var p in Process.GetProcesses())
            using (p) try { list[p.Id] = p.PrivateMemorySize64; } catch (InvalidOperationException) { /* it ended meanwhile */ }
        return list;
    }

    private static IReadOnlyList<ListSource> Apps(AppState state)
    {
        var (items, apps) = (state.System.Manage.Items, state.System.Manage.Apps);
        return
        [
            new("Apps", "Store apps", "Apps from Windows and the Microsoft Store that are installed for you. Nothing is selected for you: a hint only says that Windows itself does not need the app.", () =>
                [.. apps.List().Select(a => new ItemRow(a.FamilyName, a.Name, $"{a.Publisher}  ·  version {a.Version}", a.Installed is { } d ? $"Since {d.ToLocalTime():d}" : "Installed",
                    ListParts.Lines(a.Suggestion, a.Warning, a.NeededBy.Count > 0 ? $"Needed by: {string.Join(", ", a.NeededBy)}" : "No other app needs it.", $"Package: {a.FamilyName}"))
                {
                    CanChange = a.Protected is null, IsHint = a.Suggestion is not null && a.Protected is null, Source = a,
                    Note = ListParts.Note(a.Protected, a.Warning ?? (a.NeededBy.Count > 0 ? $"Needed by {string.Join(", ", a.NeededBy)}" : a.Suggestion is { } s ? $"Not needed by Windows. {s}" : null)),
                }).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)],
            [new("Can be removed", r => r.CanChange), new("Not needed by Windows", r => r.IsHint), ListParts.All],
            [new("ListRemove", "Remove", "\uE74D", r => r.CanChange, (page, rows) => RemoveAsync(state, page, rows))]),

            new("NewAccounts", "New accounts", "Apps that Windows installs when somebody signs in on this PC for the first time. Switching one off does not remove it from your own account.", () =>
            {
                var changed = ListParts.ChangedIds(state);
                return [.. ProvisionedHandler.List().Select(p =>
                {
                    var (id, now) = (new ItemId(ItemKind.Provisioned, p.FamilyName), items.Current(ItemKind.Provisioned, p.FamilyName, Switch.On));
                    var why = AppRules.FindProtected(p.FamilyName.Split('_')[0], isFramework: false, isSystem: false);
                    return new ItemRow(p.FamilyName, p.Name, AppRules.Suggestion(p.FamilyName.Split('_')[0]) ?? p.FamilyName, now, ListParts.Lines($"Package: {p.FamilyName}"))
                    { Item = id, IsChanged = changed.Contains(id), CanChange = why is null, IsOn = now == Switch.On, Note = ListParts.Note(why) };
                })];
            },
            [ListParts.All, ListParts.Open, ListParts.Changed],
            [
                ListParts.Set(state, "ListOff", "Do not install", "\uE711", Switch.Off, r => $"Leave {ListParts.Count(r, "app", "apps")} out of new accounts?", footer: "RemedyOs can put these back only while their files are on this PC. After that, the Microsoft Store has them."),
                ListParts.Restore(state),
            ]),

            new("Programs", "Programs", "RemedyOs only lists these. Each has its own uninstaller, which Windows Settings starts.", () =>
                [.. AppManager.Programs().Select(p => new ItemRow(p.Name, p.Name, p.Publisher, p.Bytes is { } b ? $"{b / 1048576.0:0} MB" : "", $"Version {p.Version}") { CanChange = false })],
            [ListParts.All],
            [new("ListSettings", "Open Windows Settings", "\uE713", _ => true, (_, _) => { Ui.Open("ms-settings:appsfeatures"); return Task.FromResult(false); }, NeedsRows: false)]),
        ];
    }

    private static ListSource Features(AppState state)
    {
        var items = state.System.Manage.Items;
        return new("Features", "Features", "Optional parts of Windows. Windows keeps the files, so each one can come back without a download in most cases.", () =>
            {
                var changed = ListParts.ChangedIds(state);
                return [.. FeatureHandler.List().Select(f =>
                {
                    var (id, now) = (new ItemId(ItemKind.Feature, f.Name), items.Current(ItemKind.Feature, f.Name, f.IsEnabled ? Switch.On : Switch.Off));
                    return new ItemRow(f.Name, f.Title, f.Name, now, ListParts.Lines(f.Guidance, $"Feature name: {f.Name}"))
                    { Item = id, IsChanged = changed.Contains(id), CanChange = f.Protected is null, IsOn = now == Switch.On, Note = ListParts.Note(f.Protected, f.Guidance) };
                })];
            },
            [ListParts.All, ListParts.On, ListParts.Open, ListParts.Changed],
            [
                ListParts.Set(state, "ListOff", "Switch off", "\uE711", Switch.Off, r => $"Switch off {ListParts.Count(r, "feature", "features")}?", _ => "Programs that use these features stop working until I switch them on again.", "This can take a few minutes."),
                ListParts.Set(state, "ListOn", "Switch on", "\uE73E", Switch.On, r => $"Switch on {ListParts.Count(r, "feature", "features")}?", footer: "This can take a few minutes."),
                ListParts.Restore(state),
            ]);
    }

    private static async Task<bool> RemoveAsync(AppState state, FrameworkElement page, IReadOnlyList<ItemRow> rows)
    {
        if (state.IsBusy) return false;
        var apps = rows.Select(r => (AppEntry)r.Source!).ToList();
        if (!await Ui.ReviewAsync(page, $"Remove {ListParts.Count(rows, "app", "apps")}?", apps.Select(a => new ReviewLine(a.Name, [.. new[] { a.Warning, a.NeededBy.Count > 0 ? $"Needed by {string.Join(", ", a.NeededBy)}" : null }.OfType<string>()])),
            "Only for your account. RemedyOs notes what was removed, so you can install it again from the Backup & Recovery page, as a new app without your data.", "Remove",
            "The data these apps saved on this PC is deleted with them. I accept that this cannot be undone.")) return false;
        await state.RunAsync("Could not remove", async () => await state.ReportAsync("Removed", "You can install them again from the Backup & Recovery page.", await Task.Run(() => state.System.Manage.Apps.RemoveAsync([.. apps.Select(a => a.FamilyName)])), "app"));
        return true;
    }
}
