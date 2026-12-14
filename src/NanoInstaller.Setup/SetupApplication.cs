using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using NanoInstaller.Engine;
using NanoInstaller.Wizard;

namespace NanoInstaller.Setup;

internal sealed class SetupApplication(WizardRequest request, SetupWorkflow workflow) : Application
{
    internal InstallRecord? Installed { get; private set; }
    internal bool Launch { get; private set; }

    /// <inheritdoc />
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            var wizard = new WizardWindow(request, async (choices, progress, token) =>
            {
                var options = new InstallOptions(choices.Directory, choices.AllUsers, choices.DesktopShortcut,
                    choices.StartMenuShortcut, choices.Components?.ToArray(), choices.Tasks?.ToArray(),
                    choices.Variables == null ? null : new(choices.Variables), choices.Language, choices.LaunchApplication);
                var reporter = new WizardReporter(progress, choices.Language);
                Installed = await Task.Run(() => workflow.Install(options, reporter, token), token);
                return new(true);
            });
            wizard.Closed += (_, _) => Launch = wizard.LaunchApplicationOnClose;
            lifetime.MainWindow = wizard;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
