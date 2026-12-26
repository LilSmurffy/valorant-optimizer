using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>Headers and power settings are in one list and look different.</summary>
public sealed partial class PowerTemplates : DataTemplateSelector
{
    public DataTemplate? Header { get; set; }
    public DataTemplate? Setting { get; set; }
    protected override DataTemplate? SelectTemplateCore(object item) => item is PowerHeader ? Header : Setting;
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
