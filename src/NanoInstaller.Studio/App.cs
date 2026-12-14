using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class App : Application
{
    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new StudioWindow();
            desktop.MainWindow = window;
            if (desktop.Args is [var path] && path.EndsWith(".nsiw", StringComparison.OrdinalIgnoreCase))
            {
                window.Opened += async (_, _) => await window.LoadProjectAsync(path);
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
