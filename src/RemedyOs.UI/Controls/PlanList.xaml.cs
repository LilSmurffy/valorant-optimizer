using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>The lines of a plan under their headings, as cards or as a table. The cleanup and the telemetry page show the same lines with it.</summary>
public sealed partial class PlanList : UserControl
{
    public static readonly DependencyProperty SectionsProperty = DependencyProperty.Register(nameof(Sections), typeof(IReadOnlyList<PlanSection>), typeof(PlanList), new PropertyMetadata(null));
    public IReadOnlyList<PlanSection>? Sections { get => (IReadOnlyList<PlanSection>?)GetValue(SectionsProperty); set => SetValue(SectionsProperty, value); }

    public PlanList() => InitializeComponent();

    /// <summary>Inside something that scrolls sideways, a row could be endlessly wide, and each would then choose its own columns.</summary>
    private void OnTableSize(object sender, SizeChangedEventArgs e) => ((FrameworkElement)((ScrollViewer)sender).Content).Width = Math.Max(860, e.NewSize.Width);
    private void OnKeep(object sender, RoutedEventArgs e) => ((PlanRow)((Button)sender).Tag).Choice = Choice.Keep;
    private void OnDetails(object sender, RoutedEventArgs e) { var row = (PlanRow)((HyperlinkButton)sender).Tag; row.IsOpen = !row.IsOpen; }
    private void OnPick(object sender, RoutedEventArgs e) => App.Get<CleanupViewModel>().Picked = (PlanRow)((HyperlinkButton)sender).Tag;
}

public sealed partial class PlanDetails : UserControl
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(PlanRow), typeof(PlanDetails), new PropertyMetadata(null));
    public PlanRow? Row { get => (PlanRow?)GetValue(RowProperty); set => SetValue(RowProperty, value); }

    public PlanDetails() => InitializeComponent();
}
