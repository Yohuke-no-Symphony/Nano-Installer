using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed partial class SaveTemplateViewModel(StudioLabels labels, LayoutTemplateStore library,
    string source, string baseDirectory) : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string name = "";

    [ObservableProperty]
    private string error = "";

    [ObservableProperty]
    private bool saving;

    public StudioLabels Labels { get; } = labels;
    internal event Action? Saved;
    private bool CanSave() => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var title = Name.Trim();
        Saving = true;
        try
        {
            await Task.Run(() => library.Save(title, source, baseDirectory));
        }
        catch (Exception error) when (error is ScriptException or ArgumentException or IOException or
            InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            Error = Labels.Describe(error);
            return;
        }
        finally
        {
            Saving = false;
        }
        Saved?.Invoke();
    }
}
