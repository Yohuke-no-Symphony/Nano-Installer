using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace NanoInstaller.Studio;

internal sealed partial class NewProjectDialog : Window
{
    internal NewProjectDialog(StudioLabels labels, string defaultProjectsDirectory, string? library = null)
    {
        AvaloniaXamlLoader.Load(this);
        var model = new NewProjectViewModel(labels, defaultProjectsDirectory, library) { PickPath = PickPathAsync };
        model.Created += path => Close(path);
        DataContext = model;
        Closing += (_, args) =>
        {
            if (model.Creating)
            {
                args.Cancel = true;
            }
        };
        Opened += (_, _) => this.FindControl<TextBox>("ApplicationName")!.Focus();
    }

    internal static Task<string?> CreateAsync(Window owner, StudioLabels labels, string defaultProjectsDirectory, string? library = null)
    {
        return new NewProjectDialog(labels, defaultProjectsDirectory, library).ShowDialog<string?>(owner);
    }

    private async Task<string?> PickPathAsync(string title, bool executable)
    {
        if (executable)
        {
            var selection = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = title,
                FileTypeFilter = [new("Windows (*.exe)") { Patterns = ["*.exe"] }]
            });
            return selection.FirstOrDefault()?.TryGetLocalPath();
        }
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = title });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    private void OnCancel(object? sender, RoutedEventArgs args) => Close();
}
