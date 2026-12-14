using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class WelcomeView : UserControl
{
    private readonly WelcomeViewModel welcome;

    internal WelcomeView(StudioViewModel model, string settingsDirectory, Func<string, Task> openProject)
    {
        AvaloniaXamlLoader.Load(this);
        welcome = new(model, settingsDirectory, openProject);
        DataContext = welcome;
        AttachedToVisualTree += (_, _) =>
        {
            model.PropertyChanged += OnStudioChanged;
            welcome.Reload();
        };
        DetachedFromVisualTree += (_, _) => model.PropertyChanged -= OnStudioChanged;
    }

    internal void Remember(string path) => welcome.Remember(path);
    internal void Refresh() => welcome.Refresh();

    private void OnStudioChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(StudioViewModel.Labels))
        {
            welcome.Reload();
        }
    }
}
