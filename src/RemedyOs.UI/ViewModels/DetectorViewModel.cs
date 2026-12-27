using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed partial class FindingRow(Finding finding, Action changed) : ObservableObject
{
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsChosen { get; set; }
    /// <summary>The box is only there after the user has allowed corrections.</summary>
    [ObservableProperty] public partial bool CanChoose { get; private set; }

    public Finding Finding => finding;
    public string Title => finding.Title;
    public string Area => FindingText.Of(finding.Area);
    public string About => $"{Area}  ·  {finding.Found}";
    public Confidence Confidence => finding.Confidence;
    public string Glyph => finding.Confidence switch { Confidence.Certain => "\uEA39", Confidence.Likely => "\uE7BA", _ => "\uE9CE" };
    public string State => finding.CanRepair ? "Can be corrected" : "Advice";
    public string ChooseName => $"Correct: {finding.Title}";
    public IReadOnlyList<Fact> Facts { get; } = [.. FindingText.Lines(finding).Where(l => finding.Source is null || l.Text != finding.Source).Select(l => new Fact(l.Label, l.Text))];
    public Uri? Source { get; } = finding.Source is { } link ? new(link) : null;
    public bool HasSource => Source is not null;
    public string? Page => finding.Page;
    public bool HasPage => finding.Page is { } id && PageMap.Find(id) is not null;
    public string PageLabel => finding.Page is { } id && PageMap.Find(id) is { } page ? $"Open {page.Title}" : "";

    public void Allow(bool isAllowed) { CanChoose = isAllowed && finding.CanRepair; if (!CanChoose) IsChosen = false; }
    partial void OnIsChosenChanged(bool value) => changed();
}

public sealed record FindingGroup(string Title, string Text, IReadOnlyList<FindingRow> Rows);

/// <summary>Looks for settings that do harm or nothing. Corrects only what the user allowed, chose and reviewed.</summary>
public sealed partial class DetectorViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly FileLog _log;
    private CancellationTokenSource? _cancel;

    [ObservableProperty] public partial IReadOnlyList<FindingGroup> Groups { get; private set; } = [];
    [ObservableProperty] public partial string Summary { get; private set; } = "Not looked yet.";
    [ObservableProperty] public partial string Unread { get; private set; } = "";
    [ObservableProperty] public partial bool IsScanning { get; private set; }
    [ObservableProperty] public partial bool AllowCorrections { get; set; }
    [ObservableProperty] public partial bool CanAllow { get; private set; }
    [ObservableProperty] public partial string ReviewText { get; private set; } = "";
    [ObservableProperty] public partial bool CanReview { get; private set; }

    public AppState State => _state;
    public IReadOnlyList<FindingRow> Rows { get; private set; } = [];
    public IReadOnlyList<Finding> Chosen => [.. Rows.Where(r => r.IsChosen).Select(r => r.Finding)];

    public DetectorViewModel(AppState state, FileLog log) { (_state, _log) = (state, log); Count(); }

    partial void OnAllowCorrectionsChanged(bool value) { foreach (var row in Rows) row.Allow(value); Count(); }

    private void Count()
    {
        var chosen = Rows.Count(r => r.IsChosen);
        (ReviewText, CanReview) = (chosen == 0 ? "Choose what to correct" : $"Review {chosen} correction{(chosen == 1 ? "" : "s")}", chosen > 0);
    }

    public void Stop() => _cancel?.Cancel();

    public async Task ScanAsync()
    {
        if (IsScanning) return;
        if (_state.Context is not { } context) { _state.Notify(NoticeKind.Info, "One moment", "RemedyOS is still looking at this PC."); return; }
        using var cancel = _cancel = new();
        (IsScanning, Summary) = (true, "Looking…");
        try
        {
            var result = await Task.Run(() => DetectorReader.ScanAsync(_state.System, context, _state.Audit, cancel.Token), cancel.Token);
            Rows = [.. result.Findings.Select(f => new FindingRow(f, Count))];
            foreach (var row in Rows) row.Allow(AllowCorrections);
            Groups = [.. Rows.GroupBy(r => r.Confidence).Select(g => new FindingGroup(FindingText.Of(g.Key), g.Key switch
            {
                Confidence.Certain => "These do harm or nothing at all, whatever the PC is used for.",
                Confidence.Likely => "Hardly anybody gains from these. A company or the maker of the PC can have a reason.",
                _ => "Unusual, and perhaps right for you. Read why it is here first.",
            }, [.. g]))];
            Summary = FindingText.Summary(result);
            Unread = result.Unread.Count > 0 ? $"Could not be read: {string.Join(", ", result.Unread)}." : "";
            CanAllow = result.Findings.Any(f => f.CanRepair);
        }
        catch (OperationCanceledException) { Summary = "Stopped. Nothing was changed."; }
        catch (Exception e) when (e is not OutOfMemoryException) { Summary = $"This PC could not be looked at: {e.Message}"; _log.Write($"Detector: {e}"); }
        finally { (IsScanning, _cancel) = (false, null); Count(); }
    }
}
