using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NanoInstaller.Studio;

internal sealed partial class OutlineAddViewModel(StudioViewModel model) : ObservableObject
{
    public StudioLabels Labels => model.Labels;
    public string SectionTitle => model.SectionTitle;
    public string Identifier { get; set; } = model.NewId;

    [ObservableProperty]
    private string error = "";

    internal event Action? Added;

    [RelayCommand]
    private void Submit()
    {
        if (model.TryAddEntry(Identifier, exception => Error = Labels.Describe(exception)))
        {
            Added?.Invoke();
        }
    }
}
