using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Optimization.Cleanup;

namespace RemedyOs.UI.ViewModels;

/// <summary>The words around the telemetry settings. The settings are lines of the plan of the cleanup, so nothing is counted or changed twice.</summary>
public sealed partial class TelemetryViewModel : ObservableObject
{
    public CleanupViewModel Cleanup { get; }
    public TelemetryViewModel(CleanupViewModel cleanup) { Cleanup = cleanup; cleanup.Changed += () => OnPropertyChanged(string.Empty); }

    private CleanupInventory? Pc => Cleanup.Editor.Inventory;
    private DiagnosticState? State => Cleanup.Diagnostics;
    private IReadOnlyList<PlanLine> Lines => Cleanup.TelemetryLines;
    private int Count => Lines.Count(l => l.IsSelected);

    public bool IsReady => Pc is not null && !Cleanup.IsScanning;
    public string LevelText => State?.Level switch
    {
        DiagnosticLevel.Off => "Off", DiagnosticLevel.Required => "Required data only", DiagnosticLevel.Enhanced => "Enhanced data", DiagnosticLevel.Optional => "Required and optional data", _ => "Windows does not say it",
    };
    public string SourceText => State is null ? "" : $"{State.Source}. {Pc!.Windows.Line}.{(State.Note.Length > 0 ? $" {State.Note}" : "")}";
    public string LevelNote => State is null ? "" : $"{DiagnosticState.Remains}{(DiagnosticState.KnowsOff(Pc!.Edition) ? " This edition also knows a level called Off. RemedyOS does not offer it, because it was not checked on this Windows." : " This edition of Windows has no level below Required.")}";
    public string CountText
    {
        get
        {
            string Of(int count, string what) => count == 0 ? "" : $"{count} {what}";
            return string.Join("  \u00B7  ", new[]
            {
                Of(Count, "selected"), Of(Lines.Count(l => l.State == LineState.AlreadySet), "already set"), Of(Lines.Count(l => l.State is LineState.Suggested or LineState.NeedsReview), "to decide"),
                Of(Lines.Count(l => l.State == LineState.Keep), "kept"), Of(Lines.Count(l => l.Eligibility == Eligibility.Managed), "managed"), Of(Lines.Count(l => l.Eligibility is Eligibility.NotInstalled or Eligibility.Unsupported or Eligibility.Unverified or Eligibility.Protected), "not for this PC"),
            }.Where(t => t.Length > 0));
        }
    }
    public IReadOnlyList<GuidedApp> Guides => Pc is null ? [] : Telemetry.Guides(Pc.Programs, Pc.Companions);
    public bool HasGuides => Guides.Count > 0;
    public IReadOnlyList<DiagnosticPart> Parts => Pc is null ? [] : Telemetry.Parts(Pc);
    public string FooterText => Count == 0 ? "No telemetry changes selected" : $"{Count} telemetry change{(Count == 1 ? "" : "s")} selected";
    public string ReviewText => Count == 0 ? "Review changes" : $"Review {Count} change{(Count == 1 ? "" : "s")}";
    public bool CanReview => IsReady && Count > 0;
}
