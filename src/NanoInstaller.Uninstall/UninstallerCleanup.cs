using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using NanoInstaller.Engine;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Uninstall;

internal static partial class UninstallerCleanup
{
    private const uint READ_DELETE = 0x80010000;
    private const uint OPEN_EXISTING = 3;
    private const uint OPEN_REPARSE_POINT = 0x00200000;
    private const uint DISPOSITION_EX = 21;
    private const uint DISPOSITION = 4;
    private const uint DELETE_POSIX = 3;
    private const uint DELAY_UNTIL_REBOOT = 4;

    private static string Signal(Guid id) => $@"Local\NanoInstaller.Cleanup.{id:N}";

    private static string Worker(Guid id)
    {
        var parent = WindowsAccess.IsAdministrator
            ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            : Path.GetTempPath();
        return InstallPaths.Child(InstallPaths.Root(parent), $"NanoInstaller-cleanup-{id:N}.exe");
    }

    internal static void Start(string binary)
    {
        var id = Guid.NewGuid();
        var copy = Worker(id);
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(id));
        File.Copy(binary, copy);
        try
        {
            using var child = Process.Start(new ProcessStartInfo(copy)
            {
                UseShellExecute = false,
                WorkingDirectory = Environment.SystemDirectory,
                Arguments = $"--cleanup {Environment.ProcessId} {id:N} /S"
            }) ?? throw new IOException("Unable to start cleanup.");
            for (var attempt = 0; attempt < 150; attempt++)
            {
                if (ready.WaitOne(100))
                {
                    return;
                }
                if (child.HasExited)
                {
                    break;
                }
            }
            throw new IOException("Unable to verify uninstaller cleanup.");
        }
        catch
        {
            File.Delete(copy);
            throw;
        }
    }

    internal static int Run(int pid, Guid id)
    {
        var self = Environment.ProcessPath!;
        if (!string.Equals(self, Worker(id), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Unexpected cleanup host.");
        }
        var hash = Hash(self);
        try
        {
            using var parent = Process.GetProcessById(pid);
            _ = parent.SafeHandle;
            var image = parent.MainModule?.FileName ?? throw new IOException("Unable to identify uninstall process.");
            var directory = InstallPaths.Root(Path.GetDirectoryName(image)!);
            var expected = InstallPaths.Child(directory, InstallPaths.UNINSTALLER);
            if (!string.Equals(image, expected, StringComparison.OrdinalIgnoreCase) ||
                !CryptographicOperations.FixedTimeEquals(hash, Hash(image)))
            {
                throw new InvalidDataException("Uninstaller identity mismatch.");
            }
            var installed = InstallationState.Read(directory) ?? InstallationState.InterruptedRemoval(directory)
                ?? throw new InvalidDataException("Missing installation record.");
            var platform = new WindowsInstallationPlatform();
            if (!string.Equals(platform.Find(installed.Id, installed.AllUsers) ?? platform.Pending(installed.Id, installed.AllUsers),
                    directory, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Uninstaller registration mismatch.");
            }
            using var signal = EventWaitHandle.OpenExisting(Signal(id));
            signal.Set();
            parent.WaitForExit();
            if (parent.ExitCode != 0 || InstallationState.Read(directory) != null ||
                platform.Find(installed.Id, installed.AllUsers) != null)
            {
                return 1;
            }
            for (var attempt = 0; attempt < 100; attempt++)
            {
                var current = InstallPaths.Child(InstallPaths.Root(directory), InstallPaths.UNINSTALLER);
                if (!File.Exists(current) || DeleteVerified(current, hash))
                {
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                    {
                        Directory.Delete(directory);
                    }
                    return 0;
                }
                Thread.Sleep(100);
            }
            return 1;
        }
        finally
        {
            if (!DeleteVerified(self, hash) && WindowsAccess.IsAdministrator)
            {
                _ = MoveFileEx(self, 0, DELAY_UNTIL_REBOOT);
            }
        }
    }

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    private static bool DeleteVerified(string path, byte[] hash)
    {
        using var handle = CreateFile(path, READ_DELETE, FileShare.Read | FileShare.Delete, 0, OPEN_EXISTING, OPEN_REPARSE_POINT, 0);
        if (handle.IsInvalid)
        {
            return false;
        }
        using var input = new FileStream(handle, FileAccess.Read);
        if (!CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(input)))
        {
            throw new InvalidDataException("Cleanup target changed.");
        }
        var flags = DELETE_POSIX;
        if (SetFileInformationByHandle(handle, DISPOSITION_EX, ref flags, sizeof(uint)) != 0)
        {
            return true;
        }
        flags = 1;
        return SetFileInformationByHandle(handle, DISPOSITION, ref flags, sizeof(uint)) != 0;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string file, uint access, FileShare share, nint security,
        uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    private static partial int SetFileInformationByHandle(SafeFileHandle file, uint infoClass, ref uint flags, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MoveFileEx(string source, nint destination, uint flags);
}
