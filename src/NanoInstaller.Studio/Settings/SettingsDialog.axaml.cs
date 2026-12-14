using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace NanoInstaller.Studio;

internal sealed partial class SettingsDialog : Window
{
    internal SettingsDialog(StudioLabels labels, StudioPreferences preferences)
    {
        AvaloniaXamlLoader.Load(this);
        var settings = new SettingsViewModel(labels, preferences);
        settings.PickDirectory = async () =>
        {
            var selection = await StorageProvider.OpenFolderPickerAsync(new() { Title = labels.ProjectDirectory });
            return selection.FirstOrDefault()?.TryGetLocalPath();
        };
        settings.Accepted += value => Close(value);
        DataContext = settings;
    }

    private void OnCancel(object? sender, RoutedEventArgs args) => Close();
}
