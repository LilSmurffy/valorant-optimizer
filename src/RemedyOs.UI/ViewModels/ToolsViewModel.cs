using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed record ToolRow(WindowsTool Tool, bool IsThere)
{
    public string Title => Tool.Title;
    public string Detail => IsThere ? Tool.Detail : $"{Tool.Detail} This edition of Windows does not have it.";
    public string OpenName => $"Open {Tool.Title}";
}

public sealed record ToolGroup(string Title, IReadOnlyList<ToolRow> Tools);

/// <summary>One of Windows' own checks, with how it went last.</summary>
public sealed partial class RepairRow(RepairInfo info) : ObservableObject
{
    public RepairInfo Info => info;
    public string Title => info.Title;
    public string Detail => $"{info.Detail} Takes {info.Time}.";
    public string Id => $"Repair{info.Step}";
    public string StartName => $"Start: {info.Title}";
    public string ButtonText => info.Changes ? "Repair" : "Check";

    [ObservableProperty] public partial string Result { get; set; } = "";
    [ObservableProperty] public partial bool HasResult { get; private set; }
    [ObservableProperty] public partial HealthState State { get; set; } = HealthState.Unknown;
    partial void OnResultChanged(string value) => HasResult = value.Length > 0;
}

public sealed partial class ToolsViewModel(AppState state, FileLog log) : ObservableObject
{
    private readonly IReadOnlyList<ToolRow> _all = [.. WindowsTools.All.Select(t => new ToolRow(t, t.Find() is not null))];
    private CancellationTokenSource? _stop;

    public AppState State => state;
    public IReadOnlyList<RepairRow> Repairs { get; } = [.. WindowsRepair.Steps.Select(s => new RepairRow(s))];
    [ObservableProperty] public partial IReadOnlyList<ToolGroup> Groups { get; private set; } = [];
    [ObservableProperty] public partial string CountText { get; private set; } = "";
    [ObservableProperty] public partial bool IsRunning { get; private set; }
    [ObservableProperty] public partial bool IsIdle { get; private set; } = true;
    [ObservableProperty] public partial bool CanStop { get; private set; }
    [ObservableProperty] public partial bool HasPercent { get; private set; }
    [ObservableProperty] public partial bool IsWaiting { get; private set; }
    [ObservableProperty] public partial double Percent { get; private set; }
    [ObservableProperty] public partial string RunningText { get; private set; } = "";

    public string Search { get; set { field = value; Filter(); } } = "";

    public void Filter()
    {
        var found = Search.Trim() is { Length: > 0 } words ? _all.Where(t => TextMatch.Score(words, t.Title, t.Detail) > 0).ToList() : _all;
        Groups = [.. found.GroupBy(t => t.Tool.Group).Select(g => new ToolGroup(g.Key, [.. g]))];
        CountText = found.Count == _all.Count ? $"{_all.Count} tools" : $"{found.Count} of {_all.Count} tools";
    }

    /// <summary>One at a time: Windows refuses a second one while the first is working.</summary>
    public async Task RunAsync(RepairRow row)
    {
        if (IsRunning) return;
        using var stop = _stop = new CancellationTokenSource();
        (IsRunning, IsIdle, CanStop, HasPercent, IsWaiting, Percent) = (true, false, row.Info.CanStop, false, true, 0);
        RunningText = $"{row.Title}. Started at {DateTime.Now:t}. {(row.Info.CanStop ? "You can stop it at any time." : "This cannot be stopped halfway. You can keep using the PC.")}";
        try
        {
            var progress = new Progress<double>(p => { if (IsRunning) (Percent, HasPercent, IsWaiting) = (p, true, false); });
            var result = await state.Changes.RepairWindowsAsync(row.Info.Step, progress, stop.Token);
            row.Result = $"{result.Text}{(result.Seconds > 0 ? $" It took {TimeSpan.FromSeconds(result.Seconds):h\\:mm\\:ss}, and Windows returned code 0x{result.Code:X}." : "")}{(result.Said.Length > 0 ? $"\nWindows says: {result.Said}" : "")}";
            row.State = result.Outcome switch { RepairOutcome.Fine or RepairOutcome.Repaired => HealthState.Fine, RepairOutcome.Repairable => HealthState.Attention, RepairOutcome.NotRepairable or RepairOutcome.Failed => HealthState.Problem, _ => HealthState.Unknown };
            log.Write($"Windows repair {row.Info.Step}: {result.Outcome}, code 0x{result.Code:X}, {result.Seconds:0} s.");
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or TimeoutException) { (row.Result, row.State) = (e.Message, HealthState.Problem); log.Write($"Windows repair {row.Info.Step}: {e}"); }
        finally { _stop = null; (IsRunning, IsIdle, CanStop, HasPercent, IsWaiting) = (false, true, false, false, false); }
    }

    public void Stop() { _stop?.Cancel(); CanStop = false; }
}
