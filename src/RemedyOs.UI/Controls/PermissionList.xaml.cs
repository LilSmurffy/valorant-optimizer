using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>What apps may use and when they last did, with a way to Windows Settings.</summary>
public sealed partial class PermissionList : UserControl
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(nameof(Rows), typeof(IReadOnlyList<PermissionRow>), typeof(PermissionList), new PropertyMetadata(null));
    public IReadOnlyList<PermissionRow>? Rows { get => (IReadOnlyList<PermissionRow>?)GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public PermissionList() => InitializeComponent();
    private void OnOpen(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
}
