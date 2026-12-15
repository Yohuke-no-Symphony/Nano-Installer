using System.Runtime.Versioning;
using Avalonia;
using NanoInstaller.Engine;
using NanoInstaller.Packaging;
using NanoInstaller.Platform.Windows;
using NanoInstaller.Wizard;

[assembly: SupportedOSPlatform("windows")]

namespace NanoInstaller.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0)
            {
                throw new ArgumentException("Open the generated setup executable.");
            }
            var command = InstallCommand.Parse(args[1..]);
            var installer = Path.GetFullPath(args[0]);
            using var reader = PackageReader.Open(installer);
            if (command.Operation is { } id)
            {
                return ElevatedInstall.Execute(id, reader);
            }
            var workflow = new SetupWorkflow(installer, reader, command);
            var defaults = workflow.Defaults();
            if (command.Silent || command.Upgrade)
            {
                var record = workflow.Install(defaults);
                if (command.Relaunch)
                {
                    workflow.Launch(record, true);
                }
                return workflow.RestartRequired ? ElevatedInstall.RESTART_REQUIRED : 0;
            }
            var options = new WizardOptions(defaults.Directory, defaults.AllUsers, defaults.DesktopShortcut,
                defaults.LaunchApplication, defaults.StartMenuShortcut, defaults.Components, defaults.Tasks, defaults.Variables, defaults.Language);
            var request = new WizardRequest(reader.Plan, options, workflow.IsUpgrade, RequiredBytes: reader.Files.Sum(file => file.Size),
                Environment: WizardEnvironment.Current());
            var app = new SetupApplication(request, workflow);
            AppBuilder.Configure(() => app).UsePlatformDetect().StartWithClassicDesktopLifetime([]);
            if (app.Installed == null)
            {
                return 2;
            }
            if (workflow.RestartRequired)
            {
                WindowsAccess.ShowRestartNotice(reader.Plan.Get("Name"), app.Installed.Options.Language);
            }
            if (app.Launch)
            {
                workflow.Launch(app.Installed, false);
            }
            return workflow.RestartRequired ? ElevatedInstall.RESTART_REQUIRED : 0;
        }
        catch (Exception error)
        {
            if (!args.Contains("/S", StringComparer.OrdinalIgnoreCase))
            {
                WindowsAccess.ShowError(error.Message);
            }
            return 1;
        }
    }
}
