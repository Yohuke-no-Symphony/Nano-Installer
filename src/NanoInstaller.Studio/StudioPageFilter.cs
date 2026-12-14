using CommunityToolkit.Mvvm.ComponentModel;
using NanoInstaller.Core;

namespace NanoInstaller.Studio;

internal sealed class StudioPageFilter : ObservableObject
{
    private readonly StudioField owner;

    internal StudioPageFilter(StudioField owner)
    {
        this.owner = owner;
        Pages = [.. owner.Choices.Select(id => new StudioPageChoice(id, Commit))];
        Refresh();
    }

    public StudioPageChoice[] Pages { get; }
    public string DisplayName => owner.DisplayName;
    public string Summary => owner.Value.Length == 0 ? owner.Labels.Get("Designer.AllPages")
        : string.Join(", ", LayoutPageFilter.Parse(owner.Value));

    internal void Refresh()
    {
        var selected = LayoutPageFilter.Parse(owner.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var page in Pages)
        {
            page.Update(selected.Contains(page.Id));
        }
        OnPropertyChanged(nameof(Summary));
    }

    private void Commit() => owner.Value = string.Join(',', Pages.Where(page => page.IsChecked).Select(page => page.Id));
}
