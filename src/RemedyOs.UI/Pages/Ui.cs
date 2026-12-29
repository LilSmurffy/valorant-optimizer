using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>One line of a review: what it is, and its state before and after.</summary>
internal sealed record ReviewLine(string Name, params string[] Details);

/// <summary>The tick in a review that asks for a Windows restore point before the change.</summary>
internal sealed class RestorePointChoice
{
    public bool IsWanted { get; set; }

    /// <summary>Null when it makes no sense: for harmless per-user settings, or when Windows makes no restore points on this PC.</summary>
    public static RestorePointChoice? For(bool isMachineWide, bool isRisky) =>
        (isMachineWide || isRisky) && RestorePoints.IsProtectionOn() != false ? new() { IsWanted = isRisky } : null;
}

internal static class Ui
{
    private static bool _dialogIsOpen;

    /// <summary>
    /// Every event handler runs through here. WinUI ends the process when an exception leaves an async handler,
    /// without telling Application.UnhandledException, so problems are logged and shown here instead.
    /// </summary>
    public static async void Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            App.Get<FileLog>().Write($"Unexpected error: {e}");
            App.Get<AppState>().Notify(NoticeKind.Error, "Something went wrong", e.Message);
        }
    }

    /// <summary>
    /// Returns true only when the main button was chosen. WinUI allows one dialog at a time and throws on a second,
    /// which a screen reader or a quick double press can ask for; that second request counts as "no".
    /// </summary>
    /// <param name="mainFirst">Enter chooses the main button. Only where that changes nothing yet.</param>
    public static async Task<bool> AskAsync(FrameworkElement page, ContentDialog dialog, bool mainFirst = false)
    {
        if (_dialogIsOpen) return false;
        _dialogIsOpen = true;
        try
        {
            (dialog.XamlRoot, dialog.RequestedTheme, dialog.CloseButtonText, dialog.DefaultButton) = (page.XamlRoot, page.ActualTheme, "Cancel", mainFirst ? ContentDialogButton.Primary : ContentDialogButton.Close);
            AutomationProperties.SetAutomationId(dialog, "Dialog");
            // A dialog is not inside a page, so it cannot take over the font from there
            (dialog.FontFamily, dialog.FontSize) = ((FontFamily)Application.Current.Resources["ContentControlThemeFontFamily"], (double)Application.Current.Resources["ControlContentThemeFontSize"]);
            dialog.PrimaryButtonStyle = dialog.SecondaryButtonStyle = dialog.CloseButtonStyle = (Style)Application.Current.Resources["PlainButton"];
            Look.Watch(dialog);
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally { _dialogIsOpen = false; }
    }

    public static Brush StateBrush(TweakCondition condition) => (Brush)Application.Current.Resources[condition switch
    {
        TweakCondition.Applied => "SystemFillColorSuccessBrush", TweakCondition.ChangedSince => "SystemFillColorCautionBrush",
        TweakCondition.Interrupted => "SystemFillColorCriticalBrush", _ => "TextFillColorSecondaryBrush",
    }];

    public static Brush ConfidenceBrush(Diagnostics.Confidence confidence) => HealthBrush(confidence switch
    {
        Diagnostics.Confidence.Certain => Diagnostics.HealthState.Problem, Diagnostics.Confidence.Likely => Diagnostics.HealthState.Attention, _ => Diagnostics.HealthState.Unknown,
    });

    public static Brush HealthBrush(Diagnostics.HealthState state) => (Brush)Application.Current.Resources[state switch
    {
        Diagnostics.HealthState.Fine => "SystemFillColorSuccessBrush", Diagnostics.HealthState.Attention => "SystemFillColorCautionBrush", Diagnostics.HealthState.Problem => "SystemFillColorCriticalBrush", _ => "TextFillColorSecondaryBrush",
    }];

    public static Brush AdviceBrush(AdviceLevel level) => (Brush)Application.Current.Resources[level switch { AdviceLevel.Important => "SystemFillColorCautionBrush", AdviceLevel.LeaveAlone => "SystemFillColorSuccessBrush", _ => "TextFillColorSecondaryBrush" }];

    public static Brush ResultBrush(bool hasFailed) => (Brush)Application.Current.Resources[hasFailed ? "SystemFillColorCautionBrush" : "SystemFillColorSuccessBrush"];

    private static TextBlock Plain(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    private static TextBlock Secondary(string text) => new() { Text = text, Style = (Style)Application.Current.Resources["Secondary"] };

    /// <summary>Shows exactly what will change, before and after. Returns true only when the user approves.</summary>
    /// <param name="risk">What the user has to accept with a separate tick, or null when nothing is risky.</param>
    /// <param name="problem">Why it cannot be done at all, or null.</param>
    public static Task<bool> ReviewAsync(FrameworkElement page, string title, IEnumerable<ReviewLine> lines, string footer, string action, string? risk = null, string? problem = null, RestorePointChoice? point = null) =>
        ApproveAsync(page, title, lines, footer, action, risk is null ? [] : [("AcceptRisk", risk)], problem, point);

    /// <param name="ticks">Everything the user has to accept with a tick of its own. The button works when all are ticked.</param>
    public static Task<bool> ApproveAsync(FrameworkElement page, string title, IEnumerable<ReviewLine> lines, string footer, string action, IReadOnlyList<(string Id, string Text)> ticks, string? problem = null, RestorePointChoice? point = null)
    {
        var list = new StackPanel { Spacing = 12 };
        if (problem is not null) list.Children.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Error, Message = problem });
        const int most = 60;
        var all = lines.ToList();
        foreach (var line in all.Take(most))
        {
            var item = new StackPanel();
            item.Children.Add(Plain(line.Name));
            foreach (var detail in line.Details) item.Children.Add(Secondary(detail));
            list.Children.Add(item);
        }
        if (all.Count > most) list.Children.Add(Plain($"and {all.Count - most} more"));
        list.Children.Add(Secondary(footer));
        var dialog = new ContentDialog { Title = title, PrimaryButtonText = action, IsPrimaryButtonEnabled = problem is null && ticks.Count == 0 };
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 400, Padding = new Thickness(0, 0, 12, 0) });
        var accepts = new List<CheckBox>();
        foreach (var (id, text) in ticks)
        {
            var accept = new CheckBox { Content = Plain(text), IsEnabled = problem is null };
            AutomationProperties.SetAutomationId(accept, id);
            AutomationProperties.SetName(accept, text);
            accept.Checked += (_, _) => dialog.IsPrimaryButtonEnabled = accepts.All(a => a.IsChecked == true);
            accept.Unchecked += (_, _) => dialog.IsPrimaryButtonEnabled = false;
            accepts.Add(accept);
            content.Children.Add(accept);
        }
        if (point is not null && problem is null)
        {
            const string label = "Make sure there is a Windows restore point first. Without one, nothing is changed.";
            var first = new CheckBox { Content = Plain(label), IsChecked = point.IsWanted };
            AutomationProperties.SetAutomationId(first, "RestorePointFirst");
            AutomationProperties.SetName(first, label);
            first.Checked += (_, _) => point.IsWanted = true;
            first.Unchecked += (_, _) => point.IsWanted = false;
            content.Children.Add(first);
        }
        dialog.Content = content;
        return AskAsync(page, dialog);
    }

    public static Task<bool> ConfirmAsync(FrameworkElement page, string title, string text, string action) =>
        AskAsync(page, new ContentDialog { Title = title, Content = Plain(text), PrimaryButtonText = action });

    /// <summary>A dialog with something to fill in. What changes Windows is reviewed after it, so its main button comes first.</summary>
    public static Task<bool> FillInAsync(FrameworkElement page, string title, UIElement content, string action, bool mainFirst = true) =>
        AskAsync(page, new ContentDialog { Title = title, Content = content, PrimaryButtonText = action }, mainFirst);

    /// <summary>A dialog that only shows something.</summary>
    public static async Task ShowAsync(FrameworkElement page, string title, UIElement content)
    {
        var dialog = new ContentDialog { Title = title, Content = content };
        var shown = AskAsync(page, dialog);
        dialog.CloseButtonText = "Close";
        await shown;
    }

    // ---------- Tweaks ----------

    public static async Task ApplyAsync(FrameworkElement page, AppState state, IReadOnlyCollection<string> ids)
    {
        if (state.IsBusy || state.Context is not { } context) return;
        var plan = state.System.Engine.Plan(ids, context);
        var point = RestorePointChoice.For(plan.NeedsAdministrator, plan.HighestRisk > RiskLevel.Low);
        if (await ReviewTweaksAsync(page, plan.Changes, plan.Problems, $"Make {plan.Changes.Count} change{(plan.Changes.Count == 1 ? "" : "s")}?", "Original values are saved first.", "Apply", point)) await state.ApplyAsync(ids, point?.IsWanted == true);
    }

    public static Task<bool> ReviewTweaksAsync(FrameworkElement page, IReadOnlyList<TweakStatus> changes, IReadOnlyList<PlanProblem> problems, string title, string footer, string action, RestorePointChoice? point = null, IReadOnlyList<ReviewLine>? more = null)
    {
        var plan = new ChangePlan(changes, [], problems);
        var risky = changes.Where(c => c.Tweak.Definition.Risk > RiskLevel.Low).Select(c => c.Tweak.Name).ToList();
        var lost = changes.Where(c => c.Tweak.Definition.Irreversible is not null).Select(c => c.Tweak.Name).ToList();
        string[] accept = [.. risky.Count > 0 ? [$"I accept the higher risk of: {string.Join(", ", risky)}."] : Array.Empty<string>(), .. lost.Count > 0 ? [$"I understand that something is deleted for good by: {string.Join(", ", lost)}."] : Array.Empty<string>()];
        return ReviewAsync(page, title, (more ?? []).Concat(changes.Select(c => new ReviewLine(c.Tweak.Name, [.. c.Settings.Where(s => !s.Ok).Select(s => $"{s.Label}: {s.Current}  →  {s.Wanted}"), .. Notes(c)]))),
            $"Highest risk: {plan.HighestRisk}. {(plan.NeedsAdministrator ? "Windows may ask for administrator rights." : "No administrator rights needed.")} {plan.Restart switch { RestartNeed.Restart => "Restart Windows afterwards for full effect.", RestartNeed.SignOut => "Sign out and in again afterwards for full effect.", _ => "" }}\n{footer}",
            action, accept.Length == 0 ? null : string.Join(" ", accept),
            problems.Count > 0 ? string.Join(" ", problems.Select(p => $"{p.Id}: {p.Message}")) : changes.Count == 0 && more is not { Count: > 0 } ? "There is nothing to change." : null, point);
    }

    /// <summary>What the user should know before a tweak is applied, besides the values.</summary>
    private static IEnumerable<string> Notes(TweakStatus tweak)
    {
        if (tweak.Condition == TweakCondition.ChangedSince) yield return "Something else changed this after RemedyOS had set it. Applying it again overwrites that change.";
        if (!tweak.Tweak.Definition.Disadvantages.StartsWith("None known", StringComparison.Ordinal)) yield return $"Disadvantage: {tweak.Tweak.Definition.Disadvantages}";
        if (tweak.Tweak.Definition.Irreversible is { } lost) yield return $"Cannot be undone: {lost}";
    }

    public static async Task RestoreAsync(FrameworkElement page, AppState state, string id)
    {
        var isChanged = state.Audit.FirstOrDefault(t => t.Id == id)?.Condition == TweakCondition.ChangedSince;
        if (!state.IsBusy && await ConfirmAsync(page, "Restore the original?", $"RemedyOS puts back the value Windows had before this tweak.{(isChanged ? " Something else changed it in the meantime, and restoring overwrites that change too." : "")}", "Restore")) await state.RestoreAsync([id]);
    }

    /// <summary>Shows what one step of the history would put back, and does it when the user agrees.</summary>
    public static async Task UndoAsync(FrameworkElement page, AppState state, Run run)
    {
        if (state.IsBusy || !run.CanUndo) return;
        var changed = run.UndoItems.Count == 0 ? [] : await Task.Run(() => state.System.Manage.Items.Changed().Where(c => run.UndoItems.Contains(c.Id)).ToList());
        var tweaks = state.Audit.Where(t => run.Undo.Contains(t.Id)).ToList();
        var lines = tweaks.Select(t => new ReviewLine(t.Tweak.Name, [.. t.Settings.Where(s => s.Original is not null && s.Original != s.Current).Select(s => $"{s.Label}: {s.Current}  →  {s.Original}"),
                .. t.Condition == TweakCondition.ChangedSince ? ["Something else changed this in the meantime. Undoing it overwrites that change too."] : Array.Empty<string>()]))
            .Concat(changed.Select(c => new ReviewLine(c.Label, $"{Show(c.Id.Kind, c.Current, c.Id.Target)}  →  {Show(c.Id.Kind, c.Original, c.Id.Target)}"))).ToList();
        var machine = changed.Any(c => c.Scope == SettingScope.Machine) || tweaks.Any(t => t.Tweak.Definition.RequiresAdministrator);
        if (await ReviewAsync(page, $"Undo {lines.Count} change{(lines.Count == 1 ? "" : "s")}?", lines, $"Every setting gets the value back that it had before RemedyOS first changed it. {(machine ? "Windows may ask for administrator rights." : "No administrator rights needed.")}", "Undo")) await state.UndoAsync(run);
    }

    /// <summary>Asks for the name of a profile until it is a usable one. Null when the user cancelled.</summary>
    public static Task<string?> AskNameAsync(FrameworkElement page, ProfileStore store, string title, string name, string? except = null) =>
        AskTextAsync(page, title, name, ProfileStore.MaxName, text => store.Refuse(text, except), "Save", "NewProfileName");

    /// <summary>Asks for a short text. The button only works while there is nothing wrong with it.</summary>
    /// <param name="refuse">What is wrong with a text, or null.</param>
    public static async Task<string?> AskTextAsync(FrameworkElement page, string title, string text, int longest, Func<string, string?> refuse, string button, string id = "NewName")
    {
        var box = new TextBox { Text = text, MaxLength = longest, SelectionStart = text.Length };
        AutomationProperties.SetAutomationId(box, id);
        AutomationProperties.SetName(box, title);
        var problem = Secondary("");
        AutomationProperties.SetLiveSetting(problem, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var dialog = new ContentDialog { Title = title, Content = new StackPanel { Spacing = 8, Children = { box, problem } }, PrimaryButtonText = button };
        void Check() { problem.Text = refuse(box.Text) ?? ""; dialog.IsPrimaryButtonEnabled = problem.Text.Length == 0; }
        box.TextChanged += (_, _) => Check();
        Check();
        return await AskAsync(page, dialog) ? box.Text.Trim() : null;
    }

    // ---------- Services, tasks, registry values and so on ----------

    /// <summary>A state in words, for people.</summary>
    /// <param name="target">Tells which power setting it is. Without it, its number is shown.</param>
    public static string Show(ItemKind kind, string? value, string? target = null)
    {
        if (value is null) return "not there";
        if (kind == ItemKind.ActivePlan && Guid.TryParse(value, out var plan)) return App.Get<AppState>().System.Power.NameOf(plan);
        if (kind == ItemKind.PowerSetting && target is not null && uint.TryParse(value, out var number) && PowerSettingHandler.TryParse(target, out _, out var setting, out _)
            && App.Get<AppState>().System.Power.Settings().FirstOrDefault(s => s.Id == setting) is { } info) return PowerWorkspace.Show(info, PowerWorkspace.FindNote(setting.Setting), number);
        if (kind == ItemKind.PageFile) return PageFileHandler.Describe(value);
        if (kind == ItemKind.RegistryKey) return "there";
        if (kind == ItemKind.RegistryValue && RegFile.DecodeState(value) is { } data) return ItemEngine.Show($"{RegistryBrowser.TypeName(data.Kind)}: {RegistryBrowser.Describe(data)}");
        return ItemEngine.Show(value);
    }

    /// <returns>True when the user approved. What then happened is in the notice bar.</returns>
    public static async Task<bool> ApplyItemsAsync(FrameworkElement page, AppState state, IReadOnlyList<ItemChange> changes, string title, string? risk = null, string footer = "")
    {
        if (state.IsBusy) return false;
        var items = state.System.Manage.Items;
        var read = await Task.Run(() => changes.Select(c => (Change: c, Now: items.Read(c.Id), Problem: items.Refuse(c))).ToList());
        var work = read.Where(r => r.Problem is null && r.Now != r.Change.Value).ToList();
        var refused = read.Where(r => r.Problem is not null).ToList();
        if (work.Count == 0)
        {
            state.Notify(NoticeKind.Info, "Nothing to change", refused.Count > 0 ? refused[0].Problem! : "Windows already has these states.");
            return false;
        }
        var machine = work.Any(w => items.ScopeOf(w.Change) == SettingScope.Machine);
        var lines = work.Select(w => new ReviewLine(w.Change.Label, $"{Show(w.Change.Kind, w.Now, w.Change.Target)}  →  {Show(w.Change.Kind, w.Change.Value, w.Change.Target)}")).Concat(refused.Select(r => new ReviewLine(r.Change.Label, $"Left out. {r.Problem}")));
        var point = RestorePointChoice.For(machine, risk is not null);
        if (!await ReviewAsync(page, title, lines, $"{footer}{(footer.Length > 0 ? "\n" : "")}{(machine ? "Windows may ask for administrator rights." : "No administrator rights needed.")} The original states are saved first, and you can put them back on the Restore & backups page.", "Change", risk, point: point)) return false;
        await state.ApplyItemsAsync([.. work.Select(w => w.Change)], point?.IsWanted == true);
        return true;
    }

    public static async Task<bool> RestoreItemsAsync(FrameworkElement page, AppState state, IReadOnlyList<ItemId> ids)
    {
        if (state.IsBusy) return false;
        var changed = await Task.Run(() => state.System.Manage.Items.Changed().Where(c => ids.Contains(c.Id)).ToList());
        if (changed.Count == 0 || !await ReviewAsync(page, $"Restore {changed.Count} original state{(changed.Count == 1 ? "" : "s")}?", changed.Select(c => new ReviewLine(c.Label, $"{Show(c.Id.Kind, c.Current, c.Id.Target)}  →  {Show(c.Id.Kind, c.Original, c.Id.Target)}")),
            changed.Any(c => c.Scope == SettingScope.Machine) ? "Windows may ask for administrator rights." : "No administrator rights needed.", "Restore")) return false;
        await state.RestoreItemsAsync(ids);
        return true;
    }

    // ---------- Windows ----------

    /// <summary>Opens a page of Windows Settings, a folder or a web page that RemedyOs itself chose.</summary>
    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            // The way by hand still works when a link does not
            var place = WindowsPlaces.Of(target);
            App.Get<FileLog>().Write($"{target} did not open: {e.Message}");
            App.Get<AppState>().Notify(NoticeKind.Error, $"Windows could not open {place.Name}", place.Way == target ? e.Message : $"You can get there by hand: {place.Way}");
        }
    }

    /// <summary>Opens the folder of a file with the file selected.</summary>
    public static void ShowInExplorer(string file)
    {
        if (!File.Exists(file)) { App.Get<AppState>().Notify(NoticeKind.Info, "The file is not there any more", file); return; }
        // A path cannot contain quotation marks, so it stays one argument
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{file}\"") { UseShellExecute = false })?.Dispose();
    }

    public static void OpenFolder(string folder) { Directory.CreateDirectory(folder); Open(folder); }

    /// <summary>Null when the user cancelled.</summary>
    public static async Task<string?> PickFileAsync(params string[] types)
    {
        var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.Window.AppWindow.Id);
        foreach (var type in types) picker.FileTypeFilter.Add(type);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    /// <summary>Empty when the user cancelled.</summary>
    public static async Task<IReadOnlyList<string>> PickFilesAsync(params string[] types)
    {
        var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.Window.AppWindow.Id);
        foreach (var type in types) picker.FileTypeFilter.Add(type);
        return [.. (await picker.PickMultipleFilesAsync()).Select(f => f.Path)];
    }
}
