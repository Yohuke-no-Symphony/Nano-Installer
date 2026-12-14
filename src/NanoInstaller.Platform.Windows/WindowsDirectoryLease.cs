using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NanoInstaller.Platform.Windows;

internal static partial class WindowsDirectoryLease
{
    private const uint LIST_DIRECTORY = 0x01;
    private const uint READ_ATTRIBUTES = 0x80;
    private const uint OPEN_EXISTING = 3;
    private const uint OPEN_REPARSE_POINT = 0x00200000;
    private const uint BACKUP_SEMANTICS = 0x02000000;

    internal static SafeFileHandle Pin(string path)
    {
        var handle = CreateFile(path, LIST_DIRECTORY | READ_ATTRIBUTES, FileShare.Read | FileShare.Write, 0, OPEN_EXISTING,
            BACKUP_SEMANTICS | OPEN_REPARSE_POINT, 0);
        if (!handle.IsInvalid)
        {
            return handle;
        }
        var error = new Win32Exception(Marshal.GetLastPInvokeError());
        handle.Dispose();
        throw new IOException($"{path} — {error.Message}", error);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string file, uint access, FileShare share, nint security,
        uint disposition, uint flags, nint template);
}
