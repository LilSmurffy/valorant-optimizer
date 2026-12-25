using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>One live reading with its last minute.</summary>
public sealed partial class MetricCard : UserControl
{
    public static readonly DependencyProperty MetricProperty = DependencyProperty.Register(nameof(Metric), typeof(MetricViewModel), typeof(MetricCard), new PropertyMetadata(null));
    public MetricViewModel? Metric { get => (MetricViewModel?)GetValue(MetricProperty); set => SetValue(MetricProperty, value); }
    public MetricCard() => InitializeComponent();
}

public sealed partial class FactList : UserControl
{
    public static readonly DependencyProperty FactsProperty = DependencyProperty.Register(nameof(Facts), typeof(IReadOnlyList<Fact>), typeof(FactList), new PropertyMetadata(null));
    public IReadOnlyList<Fact>? Facts { get => (IReadOnlyList<Fact>?)GetValue(FactsProperty); set => SetValue(FactsProperty, value); }
    public FactList() => InitializeComponent();
}

public sealed partial class AdviceList : UserControl
{
    public static readonly DependencyProperty AdviceProperty = DependencyProperty.Register(nameof(Advice), typeof(IReadOnlyList<AdviceItemViewModel>), typeof(AdviceList), new PropertyMetadata(null));
    public IReadOnlyList<AdviceItemViewModel>? Advice { get => (IReadOnlyList<AdviceItemViewModel>?)GetValue(AdviceProperty); set => SetValue(AdviceProperty, value); }
    public AdviceList() => InitializeComponent();
}

/// <summary>Tweaks with their state, facts and a checkbox.</summary>
public sealed partial class TweakList : UserControl
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(nameof(Model), typeof(TweakListViewModel), typeof(TweakList), new PropertyMetadata(null));
    public TweakListViewModel? Model { get => (TweakListViewModel?)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
    public TweakList() => InitializeComponent();
    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreAsync(this, Model!.State, (string)((Button)sender).Tag));
}

/// <summary>The bar at the bottom of a page with tweaks.</summary>
public sealed partial class ReviewBar : UserControl
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(nameof(Model), typeof(TweakListViewModel), typeof(ReviewBar), new PropertyMetadata(null));
    public TweakListViewModel? Model { get => (TweakListViewModel?)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
    public ReviewBar() => InitializeComponent();
    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model!.State, Model.SelectedIds));
}
