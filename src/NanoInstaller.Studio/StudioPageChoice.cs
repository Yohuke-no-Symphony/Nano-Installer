using CommunityToolkit.Mvvm.ComponentModel;

namespace NanoInstaller.Studio;

internal sealed class StudioPageChoice(string id, Action commit) : ObservableObject
{
    private bool isChecked;

    public string Id { get; } = id;
    public bool IsChecked
    {
        get => isChecked;
        set
        {
            if (SetProperty(ref isChecked, value))
            {
                commit();
            }
        }
    }

    internal void Update(bool selected) => SetProperty(ref isChecked, selected, nameof(IsChecked));
}
