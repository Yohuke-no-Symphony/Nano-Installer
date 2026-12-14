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
    private const uint QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint SYNCHRONIZE = 0x100000;

    private static string Signal(Guid id) => $@"Local\NanoInstaller.Cleanup.{id:N}";

    private static string Worker(Guid id)
    {
        var parent = WindowsAccess.IsAdministrator
            ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            : Path.GetTempPath();
        return InstallPaths.Child(InstallPaths.Root(parent), $"NanoInstaller-cleanup-{id:N}.exe");
    }

    internal static void Start(string binary, int initiator)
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
                Arguments = $"--cleanup {Environment.ProcessId} {id:N} {initiator} /S"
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

    internal static int Run(int pid, Guid id, int initiator)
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
            var platform = new WindowsInstallationPlatform();
            var (installed, _) = Program.ReadVerified(platform, directory);
            using var original = initiator == 0 ? null : OpenInitiator(initiator, expected);
            if (original != null && (!installed.AllUsers || initiator == parent.Id ||
                ProcessIdToSessionId(initiator, out var session) == 0 || session != parent.SessionId))
            {
                throw new InvalidDataException("Uninstall initiator mismatch.");
            }
            using var signal = EventWaitHandle.OpenExisting(Signal(id));
            signal.Set();
            parent.WaitForExit();
            if (parent.ExitCode != 0 || original != null && WaitForSingleObject(original, uint.MaxValue) != 0)
            {
                return 1;
            }
            for (var attempt = 0; attempt < 100; attempt++)
            {
                if (InstallationEngine.TryFinishRemoval(installed,
                        () => WindowsInstallationPlatform.RegisteredOrPending(installed.Id, installed.AllUsers),
                        path => DeleteVerified(path, hash)))
                {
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

    private static unsafe SafeProcessHandle OpenInitiator(int pid, string expected)
    {
        var handle = OpenProcess(QUERY_LIMITED_INFORMATION | SYNCHRONIZE, 0, pid);
        var length = 32768;
        var name = new char[length];
        fixed (char* buffer = name)
        {
            if (!handle.IsInvalid && QueryFullProcessImageName(handle, 0, buffer, ref length) != 0 &&
                name.AsSpan(0, length).Equals(expected.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                return handle;
            }
        }
        handle.Dispose();
        throw new InvalidDataException("Unable to verify uninstall initiator.");
    }

    [LibraryImport("kernel32.dll")]
    private static partial SafeProcessHandle OpenProcess(uint access, int inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    private static unsafe partial int QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* name, ref int length);

    [LibraryImport("kernel32.dll")]
    private static partial int ProcessIdToSessionId(int pid, out int session);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(SafeProcessHandle process, uint timeout);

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
