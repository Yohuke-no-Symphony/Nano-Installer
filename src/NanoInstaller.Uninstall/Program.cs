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
            if (args is ["--cleanup", var parent, var nonce, "/S"] && int.TryParse(parent, out var pid) &&
                Guid.TryParseExact(nonce, "N", out var id))
            {
                return UninstallerCleanup.Run(pid, id);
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
            var installed = InstallationState.Read(directory) ?? InstallationState.InterruptedRemoval(directory)
                ?? throw new InvalidDataException("Missing installation record.");
            if (command.AllUsers.HasValue && command.AllUsers != installed.AllUsers ||
                !string.Equals(platform.Find(installed.Id, installed.AllUsers) ?? platform.Pending(installed.Id, installed.AllUsers),
                    directory, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Uninstall registration or scope mismatch.");
            }
            if (!command.Silent && !WindowsAccess.ConfirmRemoval(installed.Name))
            {
                return 2;
            }
            if (installed.AllUsers && !WindowsAccess.IsAdministrator)
            {
                WindowsAccess.RequireProtected(new DirectoryInfo(directory));
                WindowsAccess.RequireProtected(new FileInfo(binary));
                using var process = Process.Start(new ProcessStartInfo(binary)
                {
                    Verb = "runas",
                    UseShellExecute = true,
                    Arguments = "/S /AllUsers",
                    WorkingDirectory = Environment.SystemDirectory
                }) ?? throw new IOException("Unable to request administrator approval.");
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new IOException("Uninstall failed. Close all running application processes and retry.");
                }
                return 0;
            }
            platform.Validate(directory, installed.AllUsers);
            UninstallerCleanup.Start(binary);
            new InstallationEngine(platform).Uninstall(directory, installed.AllUsers);
            return 0;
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
