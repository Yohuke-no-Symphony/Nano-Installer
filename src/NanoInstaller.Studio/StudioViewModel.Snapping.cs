using Avalonia.Input;

namespace NanoInstaller.Studio;

internal sealed partial class StudioViewModel
{
    internal Action<StudioPreferences>? SaveSnapPreferences { get; set; }

    public bool SnapContainer
    {
        get => preferences.SnapContainer;
        set => UpdateSnapping(preferences with { SnapContainer = value });
    }

    public bool SnapControls
    {
        get => preferences.SnapControls;
        set => UpdateSnapping(preferences with { SnapControls = value });
    }

    public bool SnapGrid
    {
        get => preferences.SnapGrid;
        set => UpdateSnapping(preferences with { SnapGrid = value });
    }

    internal DesignerSnapOptions SnapOptions(KeyModifiers modifiers) =>
        (modifiers & KeyModifiers.Alt) != 0 ? default : new(SnapContainer, SnapControls, SnapGrid);

    private void UpdateSnapping(StudioPreferences value)
    {
        if (value == preferences)
        {
            return;
        }
        var old = preferences;
        preferences = value;
        NotifySnapChanges(old);
        SaveSnapPreferences?.Invoke(preferences);
    }

    private void NotifySnapChanges(StudioPreferences old)
    {
        if (old.SnapContainer != SnapContainer)
        {
            OnPropertyChanged(nameof(SnapContainer));
        }
        if (old.SnapControls != SnapControls)
        {
            OnPropertyChanged(nameof(SnapControls));
        }
        if (old.SnapGrid != SnapGrid)
        {
            OnPropertyChanged(nameof(SnapGrid));
        }
    }
}
