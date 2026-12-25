using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

public enum NoticeKind { Info, Success, Warning, Error }

public sealed record Notice(NoticeKind Kind, string Title, string Message);

/// <summary>What all pages share: the detected PC and what Windows is really set to.</summary>
public sealed partial class AppState(RemedyOsSystem system, ChangeCoordinator changes, FileLog log) : ObservableObject
{
    [ObservableProperty] public partial SystemContext? Context { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<TweakStatus> Audit { get; private set; } = [];
    [ObservableProperty] public partial bool IsBusy { get; private set; }

    /// <summary>Raised after every fresh look at Windows.</summary>
    public event Action? Refreshed;
    /// <summary>Null takes the last notice away, because it is about something older.</summary>
    public event Action<Notice?>? Noticed;

    public RemedyOsSystem System => system;

    public void Notify(NoticeKind kind, string title, string message) => Noticed?.Invoke(new(kind, title, message));

    public Task LoadAsync() => RunAsync("Could not read this PC", async () =>
    {
        Context = await system.DetectAsync();
        await RefreshAsync();
    });

    private async Task RefreshAsync()
    {
        if (Context is not { } context) return;
        Audit = await Task.Run(() => system.Engine.Audit(context));
        Refreshed?.Invoke();
    }

    /// <summary>One operation at a time. Problems are shown and logged, never swallowed.</summary>
    public async Task RunAsync(string failureTitle, Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        Noticed?.Invoke(null);
        try { await action(); }
        catch (OperationCanceledException) { Notify(NoticeKind.Info, "Cancelled", "The operation was stopped."); }
        catch (Exception e) when (e is not OutOfMemoryException) { log.Write($"{failureTitle}: {e}"); Notify(NoticeKind.Error, failureTitle, e.Message); }
        finally { IsBusy = false; }
    }

    public Task ApplyAsync(IReadOnlyCollection<string> ids) => RunAsync("Could not apply", async () =>
    {
        if (Context is not { } context) return;
        await ReportAsync("Applied", "Every value was read back from Windows and checked.", await changes.ApplyAsync(ids, context));
    });

    public Task RestoreAsync(IReadOnlyCollection<string>? ids) => RunAsync("Could not restore", async () => await ReportAsync("Restored", "Your original settings are back.", await changes.RestoreAsync(ids)));

    public Task ImportLegacyAsync() => RunAsync("Could not import", async () =>
    {
        if (Context is not { } context) return;
        var message = await changes.ImportLegacyAsync(context);
        await RefreshAsync();
        Notify(message == ChangeCoordinator.Declined ? NoticeKind.Warning : NoticeKind.Success, "Valorant Optimizer backup", message);
    });

    private async Task ReportAsync(string verb, string success, IReadOnlyList<TweakOutcome> outcomes)
    {
        foreach (var o in outcomes) log.Write($"{verb} {o.Id}: {o.Kind}. {o.Detail}");
        await RefreshAsync();
        var failed = outcomes.Where(o => o.Kind == OutcomeKind.Failed).ToList();
        var skipped = outcomes.Where(o => o.Kind == OutcomeKind.Skipped).ToList();
        var changed = outcomes.Count(o => o.Kind == OutcomeKind.Changed);
        if (failed.Count > 0) Notify(NoticeKind.Error, $"{failed.Count} of {outcomes.Count} failed", string.Join(" ", failed.Select(f => $"{f.Id}: {f.Detail}")));
        else if (skipped.Count > 0) Notify(NoticeKind.Warning, changed > 0 ? $"{verb} {changed}, skipped {skipped.Count}" : "Nothing was changed", skipped[0].Detail);
        else Notify(NoticeKind.Success, $"{verb} {changed} change{(changed == 1 ? "" : "s")}", changed == 0 ? "Windows already had these settings." : success);
    }
}
