using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

public enum NoticeKind { Info, Success, Warning, Error }

/// <param name="Button">What the notice offers to do, together with <paramref name="Press"/>.</param>
public sealed record Notice(NoticeKind Kind, string Title, string Message, string? Button = null, Action? Press = null);

/// <summary>What all pages share: the detected PC and what Windows is really set to.</summary>
public sealed partial class AppState(RemedyOsSystem system, ChangeCoordinator changes, AppSettings settings, FileLog log) : ObservableObject
{
    [ObservableProperty] public partial SystemContext? Context { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<TweakStatus> Audit { get; private set; } = [];
    [ObservableProperty] public partial bool IsBusy { get; private set; }

    /// <summary>Raised after every fresh look at Windows.</summary>
    public event Action? Refreshed;
    /// <summary>Raised when all pages have taken over what <see cref="Refreshed"/> brought.</summary>
    public event Action? Settled;
    /// <summary>Null takes the last notice away, because it is about something older.</summary>
    public event Action<Notice?>? Noticed;

    public RemedyOsSystem System => system;
    public ChangeCoordinator Changes => changes;
    /// <summary>Where files for the user go. The sandbox has its own place, because what it writes is not real.</summary>
    public string ExportFolder { get; } = system.IsSandbox ? Path.Combine(SettingsStore.FolderFor(true), "Files") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ProductInfo.Name);

    public void Notify(NoticeKind kind, string title, string message) => Notify(new(kind, title, message));
    public void Notify(Notice notice) => Noticed?.Invoke(notice);

    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Ends when this PC was read for the first time.</summary>
    public Task ReadyAsync() => _ready.Task;

    public Task LoadAsync() => RunAsync("Could not read this PC", async () =>
    {
        Context = await system.DetectAsync(settings.Games, settings.GamePrograms);
        await RefreshAsync();
    });

    public async Task RefreshAsync()
    {
        if (Context is not { } context) return;
        Audit = await Task.Run(() => system.Engine.Audit(context));
        _ready.TrySetResult();
        Refreshed?.Invoke();
        Settled?.Invoke();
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

    /// <summary>False when the user wanted a restore point and Windows has none. Nothing may be changed then.</summary>
    public async Task<bool> HasRestorePointAsync(bool isWanted)
    {
        if (!isWanted || await changes.EnsureRestorePointAsync() is not { } why) return true;
        log.Write($"Nothing was changed, because there is no restore point: {why}");
        Notify(NoticeKind.Warning, "Nothing was changed, because there is no restore point", why);
        return false;
    }

    public Task ApplyAsync(IReadOnlyCollection<string> ids, bool restorePointFirst = false) => RunAsync("Could not apply", async () =>
    {
        if (Context is not { } context || !await HasRestorePointAsync(restorePointFirst)) return;
        await ReportAsync("Applied", "Every value was read back from Windows and checked.", await changes.ApplyAsync(ids, context));
    });

    public Task RestoreAsync(IReadOnlyCollection<string>? ids) => RunAsync("Could not restore", async () => await ReportAsync("Restored", "Your original settings are back.", await changes.RestoreAsync(ids)));

    public Task ApplyItemsAsync(IReadOnlyList<ItemChange> items, bool restorePointFirst = false) => RunAsync("Could not change this", async () =>
    {
        if (await HasRestorePointAsync(restorePointFirst)) await ReportAsync("Made", "Every change was read back from Windows and checked.", await changes.ApplyItemsAsync(items));
    });

    public Task RestoreItemsAsync(IReadOnlyCollection<ItemId> ids) => RunAsync("Could not restore", async () => await ReportAsync("Restored", "The original states are back.", await changes.RestoreItemsAsync(ids)));

    /// <summary>Puts back what one step of the history changed, as far as it still stands.</summary>
    public Task UndoAsync(Run run) => RunAsync("Could not undo", async () =>
    {
        if (Context is not { } context) return;
        var results = await changes.RunBatchAsync(changes.UndoSteps(run.Undo, run.UndoItems), context, null, null, CancellationToken.None);
        await ReportAsync("Undone", "Your original settings are back.", [.. results.Select(r => new TweakOutcome(r.Id, r.Kind, r.Detail))]);
    });

    public Task ImportLegacyAsync() => RunAsync("Could not import", async () =>
    {
        if (Context is not { } context) return;
        var message = await changes.ImportLegacyAsync(context);
        await RefreshAsync();
        Notify(message == ChangeCoordinator.Declined ? NoticeKind.Warning : NoticeKind.Success, "Valorant Optimizer backup", message);
    });

    /// <summary>Writes results to the log file, for those who want to see later what happened.</summary>
    public void Record(string verb, IEnumerable<TweakOutcome> outcomes)
    {
        foreach (var o in outcomes) log.Write($"{verb} {o.Id}: {o.Kind}. {o.Detail}");
    }

    public async Task ReportAsync(string verb, string success, IReadOnlyList<TweakOutcome> outcomes, string noun = "change")
    {
        Record(verb, outcomes);
        await RefreshAsync();
        var failed = outcomes.Where(o => o.Kind == OutcomeKind.Failed).ToList();
        var skipped = outcomes.Where(o => o.Kind == OutcomeKind.Skipped).ToList();
        var changed = outcomes.Count(o => o.Kind == OutcomeKind.Changed);
        if (failed.Count > 0) Notify(NoticeKind.Error, $"{failed.Count} of {outcomes.Count} failed", string.Join(" ", failed.Take(5).Select(f => f.Detail.StartsWith(f.Id, StringComparison.Ordinal) || f.Id.Contains(':') ? f.Detail : $"{f.Id}: {f.Detail}")));
        else if (skipped.Count > 0) Notify(NoticeKind.Warning, changed > 0 ? $"{verb} {changed}, skipped {skipped.Count}" : "Nothing was changed", skipped[0].Detail);
        else Notify(NoticeKind.Success, changed == 0 ? "Nothing to change" : $"{verb} {changed} {noun}{(changed == 1 ? "" : "s")}", changed == 0 ? "Windows already had these settings." : outcomes.FirstOrDefault(o => o.Detail.Contains(ItemEngine.AfterRestart, StringComparison.Ordinal)) is not null ? "Restart Windows to finish." : success);
    }
}
