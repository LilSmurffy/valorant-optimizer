using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Management;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class PowerPage : Page
{
    public PowerViewModel Model { get; } = App.Get<PowerViewModel>();
    public PowerPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    /// <summary>Headers are not something to click or to stop at with the Tab key.</summary>
    private void OnContainer(ListViewBase sender, ContainerContentChangingEventArgs e)
    {
        (e.ItemContainer.IsHitTestVisible, e.ItemContainer.IsTabStop) = (e.Item is PowerItem, e.Item is PowerItem);
        AutomationProperties.SetName(e.ItemContainer, e.Item.ToString());
    }

    private void OnEdit(object sender, ItemClickEventArgs e) { if (e.ClickedItem is PowerItem item) Ui.Run(() => EditAsync(item)); }

    private async Task EditAsync(PowerItem item)
    {
        var (state, row) = (Model.State, item.Row);
        if (state.IsBusy || Model.Plan is not { } plan) return;
        if (!item.CanEdit) { state.Notify(NoticeKind.Info, row.Name, item.Text); return; }
        var content = new StackPanel { Spacing = 12, MinWidth = 380 };
        TextBlock Line(string text) => new() { Text = text, Style = (Style)Application.Current.Resources["Secondary"], TextWrapping = TextWrapping.Wrap };
        content.Children.Add(Line(row.Note is { } note ? $"{note.Text}\n{note.Cost}" : row.Info.Description.Length > 0 ? $"{row.Info.Description}\nRemedyOs has no advice for this one." : "Windows does not explain this one, and RemedyOS has no advice for it."));
        if (row.NoEffect is { } none) content.Children.Add(Line(none));
        var hasBattery = state.Context?.Hardware.HasBattery != false;
        (FrameworkElement Element, Func<uint?> Read)? charger = row.Ac is { } ac ? Editor(row, "Plugged in", ac, "PowerAc") : null;
        (FrameworkElement Element, Func<uint?> Read)? battery = row.Dc is { } dc && hasBattery ? Editor(row, "On battery", dc, "PowerDc") : null;
        if (charger is { } c) content.Children.Add(c.Element);
        if (battery is { } b) content.Children.Add(b.Element);
        content.Children.Add(Line($"Windows calls it \"{row.Info.Name}\"."));
        if (!await Ui.FillInAsync(this, row.Name, content, "Continue")) return;
        var (newAc, newDc) = (charger?.Read() ?? row.Ac, battery?.Read() ?? row.Dc);
        var changes = new List<ItemChange>();
        if (newAc is { } x && x != row.Ac) changes.Add(PowerWorkspace.Change(plan.Id, row, false, x));
        if (newDc is { } y && y != row.Dc) changes.Add(PowerWorkspace.Change(plan.Id, row, true, y));
        if (changes.Count == 0) { state.Notify(NoticeKind.Info, "Nothing to change", "The plan already says this."); return; }
        await Ui.ApplyItemsAsync(this, state, changes, $"Change the plan \"{plan.Name}\"?", PowerWorkspace.FindRisk(row, newAc, newDc), plan.IsActive ? "This plan is in use, so it counts at once." : "This plan is not in use. It counts when you choose it.");
    }

    private static (FrameworkElement Element, Func<uint?> Read) Editor(PowerSettingRow row, string label, uint value, string id)
    {
        FrameworkElement element;
        Func<uint?> read;
        if (row.Info.Choices.Count > 0)
        {
            var box = new ComboBox { Header = label, ItemsSource = row.Info.Choices.Select(c => c.Name).ToList(), SelectedIndex = row.Info.Choices.ToList().FindIndex(c => c.Value == value), HorizontalAlignment = HorizontalAlignment.Stretch };
            (element, read) = (box, () => box.SelectedIndex < 0 ? null : row.Info.Choices[box.SelectedIndex].Value);
        }
        else
        {
            var isMinutes = row.Note?.IsMinutes == true;
            var divisor = isMinutes ? 60.0 : 1;
            var unit = isMinutes ? "minutes, 0 = never" : row.Info.Unit;
            var box = new NumberBox
            {
                Header = unit.Length == 0 ? label : $"{label} ({unit})", Value = value / divisor, Minimum = row.Info.Minimum / divisor, Maximum = row.Info.Maximum / divisor,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, SmallChange = isMinutes ? 5 : Math.Max(1, row.Info.Step),
            };
            (element, read) = (box, () => double.IsNaN(box.Value) ? null : (uint)Math.Round(box.Value * divisor));
        }
        AutomationProperties.SetAutomationId(element, id);
        AutomationProperties.SetName(element, $"{row.Name}, {label}");
        return (element, read);
    }

    private void OnUse(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Plan is { } plan) await Ui.ApplyItemsAsync(this, Model.State, [new(ItemKind.ActivePlan, ActivePlanHandler.Target, plan.Id.ToString(), "Power plan in use")], $"Use \"{plan.Name}\"?");
    });

    private void OnCopy(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.State.IsBusy || Model.Plan is not { } plan || await AskNameAsync("Name of the copy", $"{plan.Name} copy") is not { } name) return;
        var copy = Guid.NewGuid();
        if (await Ui.ApplyItemsAsync(this, Model.State, [new(ItemKind.PowerPlan, PowerPlanHandler.Target(copy, plan.Id), name, $"Copy of {plan.Name}")], "Make this power plan?", null, "Windows keeps using the plan it uses now.")
            && Model.Choices.FirstOrDefault(c => c.Id == copy) is { } made) Model.Plan = made;
    });

    private void OnRename(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.State.IsBusy || Model.Plan is not { } plan || await AskNameAsync("New name", plan.Name) is not { } name) return;
        await Ui.ApplyItemsAsync(this, Model.State, [new(ItemKind.PowerPlan, Model.TargetOf(plan.Id), name, "Name of the plan")], "Rename this power plan?");
    });

    private void OnRemove(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Plan is { } plan) await Ui.ApplyItemsAsync(this, Model.State, [new(ItemKind.PowerPlan, Model.TargetOf(plan.Id), null, plan.Name)], $"Remove \"{plan.Name}\"?", "The values you set in this copy are gone afterwards. I accept that.");
    });

    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportAsync);

    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.State.IsBusy || await Ui.PickFileAsync(".pow") is not { } file) return;
        if (await Ui.ConfirmAsync(this, "Add this power plan to Windows?", $"{file}\n\nIt is added next to your other plans. RemedyOS does not switch to it. Windows may ask for administrator rights.", "Add")) await Model.ImportAsync(file);
    });

    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreItemsAsync(this, Model.State, Model.ChangedHere()));

    private async Task<string?> AskNameAsync(string title, string suggestion)
    {
        const int longest = 60;
        var start = suggestion.Length > longest ? suggestion[..longest] : suggestion;
        var box = new TextBox { Text = start, MaxLength = longest, SelectionStart = start.Length };
        AutomationProperties.SetAutomationId(box, "PowerName");
        AutomationProperties.SetName(box, title);
        var dialog = new ContentDialog { Title = title, Content = box, PrimaryButtonText = "Continue" };
        void Check() => dialog.IsPrimaryButtonEnabled = PowerPlanHandler.Name().IsMatch(box.Text.Trim());
        box.TextChanged += (_, _) => Check();
        Check();
        return await Ui.AskAsync(this, dialog) ? box.Text.Trim() : null;
    }
}
