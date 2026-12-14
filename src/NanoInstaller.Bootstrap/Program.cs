using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using NanoInstaller.Packaging;

namespace NanoInstaller.Bootstrap;

[SupportedOSPlatform("windows")]
internal static partial class Program
{
    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string message, string caption, uint type);

    private static int Main(string[] args)
    {
        try
        {
            var executable = Environment.ProcessPath ?? throw new IOException("Unable to locate the installer.");
            using var package = PackageReader.Open(executable);
            using var identity = WindowsIdentity.GetCurrent();
            var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            var parent = elevated ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) : Path.GetTempPath();
            var directory = Directory.CreateDirectory(Path.Combine(parent, "Nano-" + Guid.NewGuid().ToString("N")));
            try
            {
                package.ExtractRuntime(directory.FullName);
                var start = new ProcessStartInfo(Path.Combine(directory.FullName, TemplateCatalog.SETUP))
                {
                    UseShellExecute = false,
                    WorkingDirectory = directory.FullName
                };
                start.ArgumentList.Add(executable);
                foreach (var argument in args)
                {
                    start.ArgumentList.Add(argument);
                }
                using var process = Process.Start(start) ?? throw new IOException("Unable to start the installer.");
                process.WaitForExit();
                return process.ExitCode;
            }
            finally
            {
                directory.Delete(true);
            }
        }
        catch (Exception error)
        {
            if (!args.Contains("/S", StringComparer.OrdinalIgnoreCase))
            {
                MessageBox(0, error.Message, "Nano Installer", 0x10);
            }
            return 1;
        }
    }
}
