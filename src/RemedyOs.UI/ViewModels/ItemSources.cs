using System.Diagnostics;
using Microsoft.UI.Xaml;
using RemedyOs.Management;
using RemedyOs.UI.Pages;
using Switch = RemedyOs.Management.Switch;

namespace RemedyOs.UI.ViewModels;

internal static class ListParts
{
    public static readonly ListFilter All = new("Show all", _ => true), Changed = new("Changed by RemedyOS", r => r.IsChanged), Open = new("Can be changed", r => r.CanChange), NotWindows = new("Not part of Windows", r => !r.IsFromWindows), On = new("Enabled", r => r.IsOn);

    public static string? Note(string? why, string? guidance = null) => why is not null ? $"Protected: belongs to {why}" : guidance;
    public static string Lines(params string?[] lines) => string.Join(Environment.NewLine, lines.Where(l => !string.IsNullOrWhiteSpace(l)));
    public static string When(DateTime? time) => time is { } t ? t.ToString("g") : "never";
    /// <summary>What RemedyOs has changed, with the state it had before.</summary>
    public static Dictionary<ItemId, string?> Originals(AppState state) => state.System.Manage.Items.Changed().ToDictionary(c => c.Id, c => c.Original);
    public static string? Before(Dictionary<ItemId, string?> originals, ItemId id) => originals.TryGetValue(id, out var value) ? $"Before RemedyOS changed it: {ItemEngine.Show(value)}" : null;
    public static string? By(ProgramFile file) => file.Publisher is { } name ? $"Publisher, as the file says: {name}" : null;
    public static string? Where(ProgramFile file) => file.Path is { } path ? $"File: {path}" : null;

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
        "Startup" => [Startup(state), SignInTasks(state), OwnServices(state)], "Services" => [Services(state)], "Tasks" => [Tasks(state)], "Features" => [Features(state)], "Apps" => Apps(state), _ => throw new ArgumentOutOfRangeException(nameof(page)),
    });

    private static string? RiskOfDisabling(IReadOnlyList<ItemRow> rows) => rows.Any(r => r.IsFromWindows || r.HasNote)
        ? "Some of these are part of Windows or needed by something else. I accept that a feature may stop working until I restore them." : null;

    private static ListSource Startup(AppState state) =>
            new("Startup", "Startup apps", "Programs that start when you sign in. Switching one off changes nothing else about it, and works the same way as in Task Manager. What a program has used is measured since it started.", () =>
            {
                var changed = ListParts.Originals(state);
                return [.. state.System.Manage.Startup.List().Select(s =>
                {
                    var id = new ItemId(ItemKind.Startup, s.Target);
                    var use = s.Use is { } u ? $"runs now, has used {ProcessorTime(u.Cpu)} of processor time and holds {u.PrivateBytes >> 20} MB" : s.File.Path is null || s.File.IsMissing ? null : "does not run now";
                    return new ItemRow(s.Target, s.Name, string.Join("  ·  ", new[] { s.File.Publisher, s.Source, use }.OfType<string>()), s.IsEnabled ? Switch.On : Switch.Off,
                        ListParts.Lines(s.Command, ListParts.Where(s.File), ListParts.By(s.File), $"Kept in: {s.Source}", ListParts.Before(changed, id)))
                    {
                        Source = s, Item = id, IsChanged = changed.ContainsKey(id), IsOn = s.IsEnabled, CanChange = s.Protected is null, IsHint = s.File.IsMissing,
                        Note = ListParts.Note(s.Protected, s.File.IsMissing ? $"Its program is no longer on this PC{(s.IsEnabled ? ", so Windows looks for it in vain at every sign-in" : "")}." : s.WorthALook is { } look ? $"{look}. Do you need it right after signing in?" : null),
                    };
                })];
            },
            [ListParts.All, ListParts.On, new("Worth a look", r => r.Source is StartupEntry { WorthALook: not null }), new("Program is missing", r => r.IsHint), ListParts.Changed],
            [
                ListParts.Set(state, "ListOff", "Switch off", "\uE711", Switch.Off, r => $"Stop {ListParts.Count(r, "program", "programs")} from starting by itself?"),
                ListParts.Set(state, "ListOn", "Switch on", "\uE73E", Switch.On, r => $"Let {ListParts.Count(r, "program", "programs")} start when you sign in?"),
                ListParts.Restore(state),
            ]);

    private static string ProcessorTime(TimeSpan time) => time.TotalMinutes >= 1 ? $"{time.TotalMinutes:0} min" : $"{time.TotalSeconds:0.0} s";

    /// <summary>What else starts by itself, so that the whole picture is in one place.</summary>
    private static ListSource SignInTasks(AppState state)
    {
        var tasks = Tasks(state);
        return tasks with
        {
            Id = "SignInTasks", Title = "Tasks at sign-in", Intro = "Scheduled tasks that run when you sign in or when the PC starts. The Scheduled Tasks page has all of them.", Read = () => [.. tasks.Read().Where(r => r.Source is TaskEntry { AtSignInOrStart: true })],
        };
    }

    private static ListSource OwnServices(AppState state)
    {
        var services = Services(state);
        return services with
        {
            Id = "OwnServices", Title = "Services of programs", Intro = "Services of other companies that start together with Windows. The Services page has all of them.",
            Read = () => [.. services.Read().Where(r => !r.IsFromWindows && (r.IsChanged || r.Source is ServiceEntry { StartType: ServiceHandler.Automatic or ServiceHandler.Delayed }))],
            Filters = [ListParts.All, ListParts.Open, new("Running", r => r.IsOn), ListParts.Changed],
        };
    }

    private static async Task<bool> ShowTreeAsync(FrameworkElement page, IReadOnlyList<ItemRow> rows)
    {
        var service = (ServiceEntry)rows[^1].Source!;
        var all = await Task.Run(ServiceHandler.List);
        var tree = new Microsoft.UI.Xaml.Controls.TreeView { SelectionMode = Microsoft.UI.Xaml.Controls.TreeViewSelectionMode.None, CanDragItems = false, AllowDrop = false, MinWidth = 420 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(tree, "ServiceTree");
        foreach (var (title, nothing, needs) in new[] { ("Needs these", "It needs no other service", true), ("Is needed by these", "No other service needs it", false) })
        {
            var children = ServiceNode.Tree(all, service.Name, needs);
            var top = new Microsoft.UI.Xaml.Controls.TreeViewNode { Content = children.Count > 0 ? title : nothing, IsExpanded = true };
            Fill(top, children);
            tree.RootNodes.Add(top);
        }
        await Ui.ShowAsync(page, service.DisplayName, new Microsoft.UI.Xaml.Controls.ScrollViewer { Content = tree, MaxHeight = 420 });
        return false;

        static void Fill(Microsoft.UI.Xaml.Controls.TreeViewNode parent, IReadOnlyList<ServiceNode> children)
        {
            foreach (var c in children)
            {
                var node = new Microsoft.UI.Xaml.Controls.TreeViewNode { Content = $"{c.Title}{(c.Note is null ? "" : $" ({c.Note})")}" };
                Fill(node, c.Children);
                parent.Children.Add(node);
            }
        }
    }

    private static ListSource Services(AppState state)
    {
        var items = state.System.Manage.Items;
        return new("Services", "Services", "Fewer services do not make a PC faster by themselves: idle ones use no processor time. Change one when you know that you do not need it.", () =>
            {
                var changed = ListParts.Originals(state);
                var memory = MemoryByProcess();
                var services = ServiceHandler.List();
                var sharing = services.Where(s => s.ProcessId > 0).CountBy(s => s.ProcessId).ToDictionary();
                return [.. services.Select(s =>
                {
                    var now = items.Current(ItemKind.Service, s.Name, s.StartType);
                    var use = memory.TryGetValue(s.ProcessId, out var bytes) && s.ProcessId > 0 ? $", {bytes >> 20} MB{(sharing[s.ProcessId] > 1 ? $" shared with {sharing[s.ProcessId] - 1} more" : "")}" : "";
                    var (risk, why) = s.Risk;
                    return new ItemRow(s.Name, s.DisplayName, $"{(s.IsRunning ? "Running" : "Stopped")}{use}  ·  {(s.IsPartOfWindows ? "part of Windows" : s.File.Publisher ?? "from another company")}", now,
                        ListParts.Lines(s.Description, risk == ServiceRisk.Protected ? null : $"Risk of disabling it: {risk.ToString().ToLowerInvariant()}. {why}", $"Service name: {s.Name}", ListParts.Where(s.File), ListParts.By(s.File),
                            s.Needs.Count > 0 ? $"Needs: {string.Join(", ", s.Needs)}" : null, s.NeededBy.Count > 0 ? $"Needed by: {string.Join(", ", s.NeededBy)}" : "No other service needs it.", ListParts.Before(changed, new(ItemKind.Service, s.Name))))
                    {
                        Source = s, Item = new(ItemKind.Service, s.Name), CanChange = s.Protected is null, IsFromWindows = s.IsPartOfWindows, IsOn = s.IsRunning, IsChanged = changed.ContainsKey(new(ItemKind.Service, s.Name)),
                        Note = ListParts.Note(s.Protected, s.Guidance ?? (s.IsMaker ? why : s.NeededBy.Count > 0 ? $"{s.NeededBy.Count} other{(s.NeededBy.Count == 1 ? " needs" : "s need")} it" : null)),
                    };
                })];
            },
            [ListParts.All, ListParts.Open, ListParts.NotWindows, new("Running", r => r.IsOn), new("Nothing else needs it", r => r.Source is ServiceEntry { NeededBy.Count: 0, Protected: null }), ListParts.Changed],
            [
                new("ListTree", "Connections", "\uE8F9", _ => true, ShowTreeAsync),
                ListParts.Set(state, "ListManual", "Start when needed", "\uE768", ServiceHandler.Manual, r => $"Start {ListParts.Count(r, "service", "services")} only when needed?", footer: "Works from the next start of Windows. A service that runs now keeps running."),
                ListParts.Set(state, "ListOff", "Disable", "\uE711", ServiceHandler.Disabled, r => $"Disable {ListParts.Count(r, "service", "services")}?", RiskOfDisabling, "Works from the next start of Windows. Whatever needs a disabled service cannot start it."),
                ListParts.Set(state, "ListOn", "Start with Windows", "\uE73E", ServiceHandler.Automatic, r => $"Start {ListParts.Count(r, "service", "services")} with Windows?"),
                ListParts.Set(state, "ListDelayed", "Start later", "\uE823", ServiceHandler.Delayed, r => $"Start {ListParts.Count(r, "service", "services")} a little after Windows?"),
                ListParts.Restore(state),
            ]);
    }

    private static ListSource Tasks(AppState state)
    {
        var items = state.System.Manage.Items;
        return new("Tasks", "Scheduled tasks", "Things Windows and programs do at certain times. Most Windows tasks run only while the PC is idle.", () =>
            {
                var changed = ListParts.Originals(state);
                return [.. TaskHandler.List().Select(t =>
                {
                    var now = items.Current(ItemKind.Task, t.Path, t.IsEnabled ? Switch.On : Switch.Off);
                    return new ItemRow(t.Path, t.Name, $"Last run: {ListParts.When(t.LastRun)}  ·  {(t.AtSignInOrStart ? "runs when you sign in or start the PC" : $"next run: {ListParts.When(t.NextRun)}")}", now,
                        ListParts.Lines(t.Description, $"Path: {t.Path}", string.IsNullOrWhiteSpace(t.Author) ? null : $"Made by: {t.Author}", ListParts.Before(changed, new(ItemKind.Task, t.Path))))
                    {
                        Source = t, Item = new(ItemKind.Task, t.Path), CanChange = t.Protected is null, IsFromWindows = t.IsPartOfWindows, IsOn = now == Switch.On, IsChanged = changed.ContainsKey(new(ItemKind.Task, t.Path)), Note = ListParts.Note(t.Protected),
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
                [.. apps.List().Select(a => new ItemRow(a.FamilyName, a.Name, $"{a.Publisher}  ·  {Lower(AppRules.NameOf(a.Category))}", a.Installed is { } d ? $"Since {d.ToLocalTime():d}" : "Installed",
                    ListParts.Lines(a.Suggestion, a.Warning, a.NeededBy.Count > 0 ? $"Needed by: {string.Join(", ", a.NeededBy)}" : "No other app needs it.", a.Protected is null ? a.HowBack : null, $"Package: {a.FamilyName}, version {a.Version}"))
                {
                    CanChange = a.Protected is null, IsHint = a.Suggestion is not null && a.Protected is null, Source = a,
                    Note = ListParts.Note(a.Protected, a.Warning ?? (a.NeededBy.Count > 0 ? $"Needed by {string.Join(", ", a.NeededBy)}" : a.Suggestion is { } s ? $"Not needed by Windows. {s}" : null)),
                }).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)],
            [new("Can be removed", r => r.CanChange), new("Not needed by Windows", r => r.IsHint), ListParts.All, .. Kinds(r => (r.Source as AppEntry)?.Category)],
            [new("ListRemove", "Remove", "\uE74D", r => r.CanChange, (page, rows) => RemoveAsync(state, page, rows))])
            {
                // Adding up thousands of files takes a moment, so the list is there first
                Later = rows =>
                {
                    var sizes = WindowsAppPackages.Sizes(rows.Select(r => r.Source).OfType<AppEntry>());
                    return [.. rows.Select(r => sizes.TryGetValue(r.Key, out var bytes) ? r with { Detail = $"{r.Detail}  ·  {CleanupRow.Megabytes(bytes)}", Bytes = bytes } : r)];
                },
            },

            new("NewAccounts", "New accounts", "Apps that Windows installs when somebody signs in on this PC for the first time. Switching one off does not remove it from your own account.", () =>
            {
                var changed = ListParts.Originals(state);
                return [.. ProvisionedHandler.List().Select(p =>
                {
                    var (id, now) = (new ItemId(ItemKind.Provisioned, p.FamilyName), items.Current(ItemKind.Provisioned, p.FamilyName, Switch.On));
                    var why = AppRules.FindProtected(p.FamilyName.Split('_')[0], isFramework: false, isSystem: false);
                    return new ItemRow(p.FamilyName, p.Name, AppRules.Suggestion(p.FamilyName.Split('_')[0]) ?? p.FamilyName, now, ListParts.Lines($"Package: {p.FamilyName}"))
                    { Item = id, IsChanged = changed.ContainsKey(id), CanChange = why is null, IsOn = now == Switch.On, Note = ListParts.Note(why) };
                })];
            },
            [ListParts.All, ListParts.Open, ListParts.Changed],
            [
                ListParts.Set(state, "ListOff", "Do not install", "\uE711", Switch.Off, r => $"Leave {ListParts.Count(r, "app", "apps")} out of new accounts?", footer: "RemedyOS can put these back only while their files are on this PC. After that, the Microsoft Store has them."),
                ListParts.Restore(state),
            ]),

            new("Programs", "Programs", "RemedyOS only lists these. Each has its own uninstaller, which Windows Settings starts. The sizes are what the installers wrote down.", () =>
                [.. AppManager.Programs().Select(p => new ItemRow(p.Name, p.Name, p.Publisher.Length > 0 ? p.Publisher : "Does not say who made it", p.Bytes is { } b ? CleanupRow.Megabytes(b) : "", $"Version {p.Version}") { CanChange = false, Source = p })],
            [ListParts.All, .. Kinds(r => (r.Source as DesktopProgram)?.Category)],
            [new("ListSettings", "Open Windows Settings", "\uE713", _ => true, (_, _) => { Ui.Open("ms-settings:appsfeatures"); return Task.FromResult(false); }, NeedsRows: false)]),
        ];
    }

    private static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static IEnumerable<ListFilter> Kinds(Func<ItemRow, AppCategory?> of) =>
        new[] { AppCategory.Gaming, AppCategory.OptionalWindows, AppCategory.Microsoft, AppCategory.Manufacturer, AppCategory.Other }.Select(c => new ListFilter(AppRules.NameOf(c), r => of(r) == c));

    private static ListSource Features(AppState state)
    {
        var items = state.System.Manage.Items;
        return new("Features", "Features", "Optional parts of Windows. Windows keeps the files, so each one can come back without a download in most cases.", () =>
            {
                var changed = ListParts.Originals(state);
                return [.. FeatureHandler.List().Select(f =>
                {
                    var (id, now) = (new ItemId(ItemKind.Feature, f.Name), items.Current(ItemKind.Feature, f.Name, f.IsEnabled ? Switch.On : Switch.Off));
                    return new ItemRow(f.Name, f.Title, f.Name, now, ListParts.Lines(f.Guidance, $"Feature name: {f.Name}"))
                    { Item = id, IsChanged = changed.ContainsKey(id), CanChange = f.Protected is null, IsOn = now == Switch.On, Note = ListParts.Note(f.Protected, f.Guidance) };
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
        if (!await Ui.ReviewAsync(page, $"Remove {ListParts.Count(rows, "app", "apps")}?", rows.Select(r => (Row: r, App: (AppEntry)r.Source!)).Select(x => new ReviewLine(x.App.Name, [.. new[]
            {
                x.Row.Bytes is { } bytes ? $"Frees {CleanupRow.Megabytes(bytes)}, and what it saved" : null, x.App.Warning, x.App.NeededBy.Count > 0 ? $"Needed by {string.Join(", ", x.App.NeededBy)}" : null, x.App.HowBack,
            }.OfType<string>()])),
            "Only for your account. RemedyOS notes what was removed, so you can install it again from the Backup & Recovery page, as a new app without your data.", "Remove",
            "The data these apps saved on this PC is deleted with them. I accept that this cannot be undone.")) return false;
        await state.RunAsync("Could not remove", async () => await state.ReportAsync("Removed", "You can install them again from the Backup & Recovery page.", await Task.Run(() => state.System.Manage.Apps.RemoveAsync([.. apps.Select(a => a.FamilyName)])), "app"));
        return true;
    }
}
