using System.Diagnostics;
using System.Runtime.Versioning;
using NanoInstaller.Engine;
using NanoInstaller.Platform.Windows;

[assembly: SupportedOSPlatform("windows")]

namespace NanoInstaller.Uninstall;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args is ["--cleanup", var parent, var nonce, var launcher, "/S"] && int.TryParse(parent, out var pid) &&
                int.TryParse(launcher, out var launcherId) && launcherId >= 0 &&
                Guid.TryParseExact(nonce, "N", out var id))
            {
                return UninstallerCleanup.Run(pid, id, launcherId);
            }
            var initiator = 0;
            if (args is ["/S", "/AllUsers", "--initiator", var original] && WindowsAccess.IsAdministrator &&
                int.TryParse(original, out initiator) && initiator > 0)
            {
                args = args[..2];
            }
            var command = InstallCommand.Parse(args, uninstall: true);
            var binary = Environment.ProcessPath ?? throw new InvalidDataException("Unable to identify the uninstaller.");
            var directory = InstallPaths.Root(Path.GetDirectoryName(binary)!);
            if (!Path.GetFileName(binary).Equals(InstallPaths.UNINSTALLER, StringComparison.OrdinalIgnoreCase) ||
                command.Directory != null && !string.Equals(InstallPaths.Root(command.Directory), directory, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The uninstall path cannot be overridden.");
            }
            var platform = new WindowsInstallationPlatform();
            var (installed, recovering) = ReadVerified(platform, directory);
            if (command.AllUsers.HasValue && command.AllUsers != installed.AllUsers)
            {
                throw new InvalidDataException("Uninstall registration or scope mismatch.");
            }
            var session = new UninstallSession(installed, scope => WindowsInstallationPlatform.RegisteredOrPending(installed.Id, scope))
            {
                Silent = command.Silent,
                Elevated = WindowsAccess.IsAdministrator,
                Recovering = recovering,
                ApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                PinDirectory = WindowsDirectoryLease.Pin
            };
            var dialog = new UninstallDialog(installed.Name, session);
            return session.Run(dialog.Confirm, () =>
            {
                if (!recovering && !command.Silent)
                {
                    WindowsInstallationPlatform.VerifyInventory(installed);
                    if (platform.Pending(installed.Id, installed.AllUsers) != null ||
                        Directory.Exists(InstallPaths.Child(directory, InstallPaths.WORKSPACE)))
                    {
                        throw new IOException("The installation changed during confirmation. Retry the uninstall.");
                    }
                }
                Remove(platform, installed, binary, initiator);
            }, dialog.Warn) ? 0 : 2;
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

    internal static (InstallRecord Record, bool Recovering) ReadVerified(WindowsInstallationPlatform platform, string directory)
    {
        var change = InstallationEngine.ReadChange(directory);
        var record = InstallationState.Read(directory) ?? (change is { Next: null } ? change.Previous : null)
            ?? throw new InvalidDataException("Missing installation record.");
        InstallationState.Verify(record, directory, record.Id, record.AllUsers);
        var pending = platform.Pending(record.Id, record.AllUsers);
        if (!string.Equals(platform.Find(record.Id, record.AllUsers) ?? pending, directory, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Uninstall registration mismatch.");
        }
        if (change == null)
        {
            WindowsInstallationPlatform.VerifyInventory(record);
        }
        else
        {
            if (change.ProductId != record.Id || change.AllUsers != record.AllUsers ||
                !string.Equals(change.Directory, directory, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Uninstall recovery record mismatch.");
            }
            platform.ValidateRecovery(change);
        }
        return (record, change != null || pending != null || Directory.Exists(InstallPaths.Child(directory, InstallPaths.WORKSPACE)));
    }

    private static void Remove(WindowsInstallationPlatform platform, InstallRecord installed, string binary, int initiator)
    {
        var directory = installed.Directory;
        if (installed.AllUsers && !WindowsAccess.IsAdministrator)
        {
            WindowsAccess.RequireProtected(new DirectoryInfo(directory));
            WindowsAccess.RequireProtected(new FileInfo(binary));
            using var process = Process.Start(new ProcessStartInfo(binary)
            {
                Verb = "runas",
                UseShellExecute = true,
                Arguments = $"/S /AllUsers --initiator {Environment.ProcessId}",
                WorkingDirectory = Environment.SystemDirectory
            }) ?? throw new IOException("Unable to request administrator approval.");
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new IOException("Uninstall failed. Close all running application processes and retry.");
            }
            return;
        }
        platform.Validate(directory, installed.AllUsers);
        UninstallerCleanup.Start(binary, initiator);
        new InstallationEngine(platform).Uninstall(directory, installed.AllUsers);
    }
}
