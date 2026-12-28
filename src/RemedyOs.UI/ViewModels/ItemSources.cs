using System.Diagnostics;
using Microsoft.UI.Xaml;
using RemedyOs.Management;
using RemedyOs.Optimization.Cleanup;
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
public sealed class ListModels(AppState state, CleanupViewModel cleanup)
{
    private readonly Dictionary<string, ItemListViewModel> _models = [];

    public ItemListViewModel For(string page) => _models.TryGetValue(page, out var model) ? model : _models[page] = new(state, page switch
    {
        "Startup" => [Startup(state), SignInTasks(state), OwnServices(state)], "Services" => [SuggestedServices(state), Services(state) with { Title = "All services" }], "Tasks" => [Tasks(state)], "Features" => [Features(state)], "Apps" => Apps(state, cleanup), _ => throw new ArgumentOutOfRangeException(nameof(page)),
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

    /// <summary>Only what the cleanup knows about, what this PC can do without, and what the user did not say they need.</summary>
    private ListSource SuggestedServices(AppState state)
    {
        var services = Services(state);
        return services with
        {
            Id = "SuggestedServices", Title = "Suggestions", Intro = "Fewer services do not make a PC faster by themselves, so this list is short on purpose. Nothing is selected for you.", IsGrouped = true,
            EmptyText = "No service changes recommended", Filters = [ListParts.All],
            Read = () =>
            {
                var rows = services.Read();
                var pc = CleanupScanner.About(state.Context!) with { Services = [.. rows.Select(r => (ServiceEntry)r.Source! with { StartType = r.State })] };
                return [.. CleanupPlanner.Suggest(pc, CleanupKind.Service, CleanupPreset.Custom, cleanup.Editor.Choices).Select(l => rows.First(r => r.Key.Equals(l.Rule.Targets[0], StringComparison.OrdinalIgnoreCase)) with
                {
                    Group = l.Rule.Keep.Length > 0 ? $"You do without: {string.Join(", ", l.Rule.Keep.Select(k => CleanupText.Describe(k).Name))}" : l.Rule.Group,
                    Note = $"Suggested: {l.Proposed}. {l.Rule.Stops}",
                })];
            },
            Actions = [KeepAction(rule => rule.Kind == CleanupKind.Service), .. services.Actions],
        };
    }

    /// <summary>The same memory as on the cleanup page: what is kept there is not suggested here, and the other way round.</summary>
    private ListAction KeepAction(Func<CleanupRule, bool> belongs) => new("ListKeep", "Always keep", "\uE718", r => r.CanChange, (_, rows) =>
    {
        var rules = CleanupCatalog.Load().Rules.Where(r => belongs(r) && rows.Any(x => r.Targets.Contains(x.Key, StringComparer.OrdinalIgnoreCase))).ToList();
        cleanup.Editor.Change(rules.Aggregate(cleanup.Editor.Choices, (c, r) => c.WithAlwaysKeep(r.Id, true)));
        cleanup.State.Notify(NoticeKind.Success, $"Kept {rules.Count}", "RemedyOS no longer suggests it. You can change that under Clean up, in the details.");
        return Task.FromResult(true);
    });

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
                    return new ItemRow(s.Name, s.DisplayName, $"{(s.IsRunning ? "Running now" : "Not running")}{use}  ·  {(s.IsPartOfWindows ? "part of Windows" : s.File.Publisher ?? "from another company")}", now,
                        ListParts.Lines(s.Description, risk == ServiceRisk.Protected ? null : $"Risk of disabling it: {risk.ToString().ToLowerInvariant()}. {why}", $"Service name: {s.Name}", ListParts.Where(s.File), ListParts.By(s.File),
                            s.Needs.Count > 0 ? $"Needs: {string.Join(", ", s.Needs)}" : null, s.NeededBy.Count > 0 ? $"Needed by: {string.Join(", ", s.NeededBy)}" : "No other service needs it.", ListParts.Before(changed, new(ItemKind.Service, s.Name))))
                    {
                        StateLabel = $"Startup mode: {now}", Source = s, Item = new(ItemKind.Service, s.Name), CanChange = s.Protected is null, IsFromWindows = s.IsPartOfWindows, IsOn = s.IsRunning, IsChanged = changed.ContainsKey(new(ItemKind.Service, s.Name)),
                        Note = ListParts.Note(s.Protected, s.Guidance ?? (s.IsMaker ? why : s.NeededBy.Count > 0 ? $"{s.NeededBy.Count} other{(s.NeededBy.Count == 1 ? " needs" : "s need")} it" : null)),
                    };
                })];
            },
            [ListParts.All, ListParts.Open, ListParts.NotWindows, new("Running", r => r.IsOn), new("Nothing else needs it", r => r.Source is ServiceEntry { NeededBy.Count: 0, Protected: null }), ListParts.Changed],
            [
                new("ListTree", "Show connections", "\uE8F9", _ => true, ShowTreeAsync),
                ListParts.Set(state, "ListManual", "Set to Manual", "\uE768", ServiceHandler.Manual, r => $"Start {ListParts.Count(r, "service", "services")} only when needed?", footer: "Works from the next start of Windows. A service that runs now keeps running."),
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

    private IReadOnlyList<ListSource> Apps(AppState state, CleanupViewModel cleanup)
    {
        var (items, apps) = (state.System.Manage.Items, state.System.Manage.Apps);
        var remove = new ListAction("ListRemove", "Review removal", "\uE74D", r => r.CanChange, (page, rows) => RemoveAsync(state, page, rows));

        static ItemRow Row(AppEntry a) => new(a.FamilyName, a.Name, $"{a.Publisher}  \u00B7  {Lower(AppRules.NameOf(a.Category))}", a.Installed is { } d ? $"Since {d.ToLocalTime():d}" : "Installed",
            ListParts.Lines(a.Suggestion, a.Warning, a.NeededBy.Count > 0 ? $"Needed by: {string.Join(", ", a.NeededBy)}" : "No other app needs it.", a.Protected is null ? a.HowBack : null, a.Installed is { } since ? $"Here since {since.ToLocalTime():d}" : null, $"Package: {a.FamilyName}, version {a.Version}"))
        {
            CanChange = a.Protected is null, Source = a, StateLabel = "", AsksToKeep = true,
            Note = ListParts.Note(a.Protected, a.Warning ?? (a.NeededBy.Count > 0 ? $"Needed by {string.Join(", ", a.NeededBy)}" : null)),
        };

        ListSource Of(string id, string title, string intro, params AppCategory[] kinds) => new(id, title, intro,
            () => [.. apps.List().Where(a => kinds.Contains(a.Category)).Select(Row).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)],
            kinds.Contains(AppCategory.Essential) ? [new("Can be removed", r => r.CanChange), ListParts.All, .. Kinds(r => (r.Source as AppEntry)?.Category).Where(k => k.Name != AppRules.NameOf(AppCategory.Other) && k.Name != AppRules.NameOf(AppCategory.Manufacturer))] : [ListParts.All], [remove])
        {
            Hint = "Everything stays until you select it for removal and approve the review",
            // Adding up thousands of files takes a moment, so the list is there first
            Later = rows =>
            {
                var sizes = WindowsAppPackages.Sizes(rows.Select(r => r.Source).OfType<AppEntry>());
                return [.. rows.Select(r => sizes.TryGetValue(r.Key, out var bytes) ? r with { Detail = $"{r.Detail}  \u00B7  {CleanupRow.Megabytes(bytes)}", Bytes = bytes } : r)];
            },
        };

        return
        [
            Of("Suggested", "Suggested", "Optional apps that Windows and its features do not need. Read what you give up, then decide about each one. Nothing is selected for you.") with
            {
                IsGrouped = true, EmptyText = "No app to suggest. What is here is either needed, kept by you, or something you installed yourself.", Filters = [ListParts.All], Actions = [KeepAction(rule => rule.Kind == CleanupKind.App), remove],
                Read = () =>
                {
                    var list = apps.List();
                    return [.. CleanupPlanner.Suggest(CleanupScanner.About(state.Context!) with { Apps = list }, CleanupKind.App, CleanupPreset.Balanced, cleanup.Editor.Choices)
                        .SelectMany(l => l.Steps.Select(s => list.FirstOrDefault(a => a.FamilyName == s.Target)).OfType<AppEntry>().Select(a => Row(a) with { Group = l.Rule.Group, Detail = l.Rule.What, Note = l.Rule.Stops }))];
                },
            },
            Of("Apps", "Apps you installed", "Store apps from other companies. You or another program put them here, so RemedyOS does not suggest removing any of them.", AppCategory.Other),
            Of("WindowsExtras", "Windows extras", "Apps that came with Windows, from Microsoft or for games. That one can be removed does not mean that it should be.", AppCategory.OptionalWindows, AppCategory.Microsoft, AppCategory.Gaming, AppCategory.Essential),
            Of("HardwareTools", "Hardware tools to keep", "They control parts of this PC: graphics, sound, special keys, screens. Keep them unless you know what replaces them.", AppCategory.Manufacturer),

            new("Programs", "Desktop programs", "RemedyOS only lists these. Each has its own uninstaller, which Windows Settings starts. The sizes are what the installers wrote down.", () =>
                [.. AppManager.Programs().Select(p => new ItemRow(p.Name, p.Name, p.Publisher.Length > 0 ? p.Publisher : "Does not say who made it", p.Bytes is { } b ? CleanupRow.Megabytes(b) : "", $"Version {p.Version}") { CanChange = false, Source = p })],
            [ListParts.All, .. Kinds(r => (r.Source as DesktopProgram)?.Category)],
            [new("ListSettings", "Open installed apps in Windows", "\uE713", _ => true, (_, _) => { Ui.Open("ms-settings:appsfeatures"); return Task.FromResult(false); }, NeedsRows: false)]),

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
            ])
            { IsAdvanced = true },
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
            "Only for your account. RemedyOS notes what was removed, so you can install it again from the Restore & backups page, as a new app without your data.", "Remove",
            "The data these apps saved on this PC is deleted with them. I accept that this cannot be undone.")) return false;
        await state.RunAsync("Could not remove", async () => await state.ReportAsync("Removed", "You can install them again from the Restore & backups page.", await Task.Run(() => state.System.Manage.Apps.RemoveAsync([.. apps.Select(a => a.FamilyName)])), "app"));
        return true;
    }
}
