using CommunityToolkit.Mvvm.ComponentModel;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal sealed partial class WizardChoice : ObservableObject
{
    [ObservableProperty]
    private bool selected;

    internal WizardChoice(PlanItem item, IReadOnlyList<string>? defaults)
    {
        Item = item;
        IsEnabled = !bool.TryParse(item.Get("Required"), out var required) || !required;
        Selected = !IsEnabled || (defaults?.Contains(item.Id, StringComparer.OrdinalIgnoreCase) ??
            item.Get("Selected").Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    internal PlanItem Item { get; }
    public string Name { get; private set; } = "";
    public bool IsEnabled { get; }
    public bool Visible { get; private set; } = true;

    internal void Update(string language, IReadOnlyDictionary<string, string> variables)
    {
        Name = Item.Get($"Name.{language}", Item.Get("Name", Item.Id));
        Visible = ConditionEvaluator.Evaluate(Item.Get("Condition"), variables);
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Visible));
    }
}
