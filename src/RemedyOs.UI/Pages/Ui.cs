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
    public static async Task<bool> AskAsync(FrameworkElement page, ContentDialog dialog)
    {
        if (_dialogIsOpen) return false;
        _dialogIsOpen = true;
        try
        {
            (dialog.XamlRoot, dialog.RequestedTheme, dialog.CloseButtonText, dialog.DefaultButton) = (page.XamlRoot, page.ActualTheme, "Cancel", ContentDialogButton.Close);
            AutomationProperties.SetAutomationId(dialog, "Dialog");
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally { _dialogIsOpen = false; }
    }

    public static Brush StateBrush(TweakCondition condition) => (Brush)Application.Current.Resources[condition switch
    {
        TweakCondition.Applied => "SystemFillColorSuccessBrush", TweakCondition.ChangedSince => "SystemFillColorCautionBrush",
        TweakCondition.Interrupted => "SystemFillColorCriticalBrush", _ => "TextFillColorSecondaryBrush",
    }];

    public static Brush ResultBrush(bool hasFailed) => (Brush)Application.Current.Resources[hasFailed ? "SystemFillColorCautionBrush" : "SystemFillColorSuccessBrush"];

    private static TextBlock Plain(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    private static TextBlock Secondary(string text) => new() { Text = text, Style = (Style)Application.Current.Resources["Secondary"] };

    /// <summary>Shows exactly what will change, before and after. Returns true only when the user approves.</summary>
    /// <param name="risk">What the user has to accept with a separate tick, or null when nothing is risky.</param>
    /// <param name="problem">Why it cannot be done at all, or null.</param>
    public static Task<bool> ReviewAsync(FrameworkElement page, string title, IEnumerable<ReviewLine> lines, string footer, string action, string? risk = null, string? problem = null, RestorePointChoice? point = null)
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
        var dialog = new ContentDialog { Title = title, PrimaryButtonText = action, IsPrimaryButtonEnabled = problem is null && risk is null };
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 400, Padding = new Thickness(0, 0, 12, 0) });
        if (risk is not null)
        {
            var accept = new CheckBox { Content = Plain(risk), IsEnabled = problem is null };
            AutomationProperties.SetAutomationId(accept, "AcceptRisk");
            AutomationProperties.SetName(accept, risk);
            accept.Checked += (_, _) => dialog.IsPrimaryButtonEnabled = true;
            accept.Unchecked += (_, _) => dialog.IsPrimaryButtonEnabled = false;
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

    /// <summary>A dialog with something to fill in.</summary>
    public static Task<bool> FillInAsync(FrameworkElement page, string title, UIElement content, string action) =>
        AskAsync(page, new ContentDialog { Title = title, Content = content, PrimaryButtonText = action });

    // ---------- Tweaks ----------

    public static async Task ApplyAsync(FrameworkElement page, AppState state, IReadOnlyCollection<string> ids)
    {
        if (state.IsBusy || state.Context is not { } context) return;
        var plan = state.System.Engine.Plan(ids, context);
        var point = RestorePointChoice.For(plan.NeedsAdministrator, plan.HighestRisk > RiskLevel.Low);
        if (await ReviewTweaksAsync(page, plan.Changes, plan.Problems, $"Make {plan.Changes.Count} change{(plan.Changes.Count == 1 ? "" : "s")}?", "Original values are saved first.", "Apply", point)) await state.ApplyAsync(ids, point?.IsWanted == true);
    }

    public static Task<bool> ReviewTweaksAsync(FrameworkElement page, IReadOnlyList<TweakStatus> changes, IReadOnlyList<PlanProblem> problems, string title, string footer, string action, RestorePointChoice? point = null)
    {
        var plan = new ChangePlan(changes, [], problems);
        var risky = changes.Where(c => c.Tweak.Definition.Risk > RiskLevel.Low).Select(c => c.Tweak.Name).ToList();
        return ReviewAsync(page, title, changes.Select(c => new ReviewLine(c.Tweak.Name, [.. c.Settings.Where(s => !s.Ok).Select(s => $"{s.Label}: {s.Current}  →  {s.Wanted}")])),
            $"Highest risk: {plan.HighestRisk}. {(plan.NeedsAdministrator ? "Windows may ask for administrator rights." : "No administrator rights needed.")} {(plan.Restart == RestartNeed.Restart ? "Restart Windows afterwards for full effect." : "")}\n{footer}",
            action, risky.Count == 0 ? null : $"I accept the higher risk of: {string.Join(", ", risky)}",
            problems.Count > 0 ? string.Join(" ", problems.Select(p => $"{p.Id}: {p.Message}")) : changes.Count == 0 ? "There is nothing to change." : null, point);
    }

    public static async Task RestoreAsync(FrameworkElement page, AppState state, string id)
    {
        if (!state.IsBusy && await ConfirmAsync(page, "Restore the original?", "RemedyOs puts back the value Windows had before this tweak.", "Restore")) await state.RestoreAsync([id]);
    }

    // ---------- Services, tasks, registry values and so on ----------

    /// <summary>A state in words, for people.</summary>
    public static string Show(ItemKind kind, string? value)
    {
        if (value is null) return "not there";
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
        var lines = work.Select(w => new ReviewLine(w.Change.Label, $"{Show(w.Change.Kind, w.Now)}  →  {Show(w.Change.Kind, w.Change.Value)}")).Concat(refused.Select(r => new ReviewLine(r.Change.Label, $"Left out. {r.Problem}")));
        var point = RestorePointChoice.For(machine, risk is not null);
        if (!await ReviewAsync(page, title, lines, $"{footer}{(footer.Length > 0 ? "\n" : "")}{(machine ? "Windows may ask for administrator rights." : "No administrator rights needed.")} The original states are saved first, and you can put them back on the Backup & Recovery page.", "Change", risk, point: point)) return false;
        await state.ApplyItemsAsync([.. work.Select(w => w.Change)], point?.IsWanted == true);
        return true;
    }

    public static async Task<bool> RestoreItemsAsync(FrameworkElement page, AppState state, IReadOnlyList<ItemId> ids)
    {
        if (state.IsBusy) return false;
        var changed = await Task.Run(() => state.System.Manage.Items.Changed().Where(c => ids.Contains(c.Id)).ToList());
        if (changed.Count == 0 || !await ReviewAsync(page, $"Restore {changed.Count} original state{(changed.Count == 1 ? "" : "s")}?", changed.Select(c => new ReviewLine(c.Label, $"{Show(c.Id.Kind, c.Current)}  →  {Show(c.Id.Kind, c.Original)}")),
            changed.Any(c => c.Scope == SettingScope.Machine) ? "Windows may ask for administrator rights." : "No administrator rights needed.", "Restore")) return false;
        await state.RestoreItemsAsync(ids);
        return true;
    }

    // ---------- Windows ----------

    /// <summary>Opens a page of Windows Settings, a folder or a web page that RemedyOs itself chose.</summary>
    public static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    public static void OpenFolder(string folder) { Directory.CreateDirectory(folder); Open(folder); }

    /// <summary>Null when the user cancelled.</summary>
    public static async Task<string?> PickFileAsync(params string[] types)
    {
        var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.Window.AppWindow.Id);
        foreach (var type in types) picker.FileTypeFilter.Add(type);
        return (await picker.PickSingleFileAsync())?.Path;
    }
}
