using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>Headers and tweaks are in one list and look different.</summary>
public sealed partial class TweakTemplates : DataTemplateSelector
{
    public DataTemplate? Header { get; set; }
    public DataTemplate? Tweak { get; set; }
    public DataTemplate? Fold { get; set; }
    protected override DataTemplate? SelectTemplateCore(object item) => item switch { TweakHeader => Header, TweakFold => Fold, _ => Tweak };
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
