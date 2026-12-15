using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using NanoInstaller.Engine;

namespace NanoInstaller.Platform.Windows;

/// <summary>Windows installation privileges and machine-wide target restrictions.</summary>
public static partial class WindowsAccess
{
    public static bool IsAdministrator
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>Returns the conventional per-user or machine-wide program directory.</summary>
    public static string DefaultDirectory(string name, bool allUsers)
    {
        var parent = allUsers ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        return InstallPaths.Child(parent, name);
    }

    internal static void Validate(string root, bool allUsers)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!Environment.Is64BitOperatingSystem || root.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase) ||
            new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData }
                .Any(folder => root.Equals(Environment.GetFolderPath(folder), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("A dedicated product directory on 64-bit Windows is required.");
        }
        if (!allUsers && IsAdministrator)
        {
            throw new UnauthorizedAccessException("Run the installer without elevation for a per-user installation.");
        }
        if (allUsers)
        {
            if (!IsAdministrator)
            {
                throw new UnauthorizedAccessException("All-users installation requires administrator approval.");
            }
            var directory = new DirectoryInfo(root);
            while (!directory.Exists)
            {
                directory = directory.Parent ?? throw new DirectoryNotFoundException(root);
            }
            RequireProtected(directory);
            for (var parent = directory.Parent; parent?.Parent != null; parent = parent.Parent)
            {
                RequireProtected(parent);
            }
            if (directory.FullName.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                ValidateTree(directory);
            }
        }
    }

    private static void ValidateTree(DirectoryInfo directory)
    {
        foreach (var item in directory.EnumerateFileSystemInfos())
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Unsupported installation link: {item.FullName}");
            }
            RequireProtected(item);
            if (item is DirectoryInfo child)
            {
                ValidateTree(child);
            }
        }
    }

    /// <summary>Rejects files or directories writable by a non-administrative identity before elevation.</summary>
    public static void RequireProtected(FileSystemInfo path)
    {
        FileSystemSecurity permissions = path is FileInfo file ? file.GetAccessControl() : ((DirectoryInfo)path).GetAccessControl();
        const FileSystemRights modify = FileSystemRights.Write | FileSystemRights.ChangePermissions |
            FileSystemRights.TakeOwnership | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles;
        static bool Trusted(IdentityReference? sid) => sid?.Value is "S-1-5-32-544" or "S-1-5-18"
            or "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        if (!Trusted(permissions.GetOwner(typeof(SecurityIdentifier))) ||
            permissions.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Any(rule => rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & modify) != 0 &&
                    !rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly) && !Trusted(rule.IdentityReference)))
        {
            throw new UnauthorizedAccessException($"A protected installation path is required: {path.FullName}");
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string message, string title, uint flags);

    /// <summary>Shows a native error when no installer window is available.</summary>
    public static void ShowError(string message) => MessageBox(0, message, "Nano Installer", 0x10);

    /// <summary>Informs interactive users when a prerequisite requested a restart.</summary>
    public static void ShowRestartNotice(string name, string? language)
    {
        var message = language switch
        {
            "zh-CN" => "安装已完成。请重启 Windows 以完成依赖安装。",
            "ja-JP" => "インストールが完了しました。前提ソフトウェアの設定を完了するには Windows を再起動してください。",
            _ => "Installation complete. Restart Windows to finish setting up the prerequisites."
        };
        MessageBox(0, message, name, 0x40);
    }

    internal static void ShowWarning(string name, string message) => MessageBox(0, message, name, 0x30);

    internal static bool ConfirmEnvironmentReplacement(InstallRecord record, string name)
    {
        const uint YES_NO = 0x04;
        const uint WARNING = 0x30;
        const uint DEFAULT_NO = 0x100;
        const uint FOREGROUND = 0x10000;
        const int YES = 6;
        const int NO = 7;
        var message = record.Options.Language switch
        {
            "zh-CN" => $"{(record.AllUsers ? "系统" : "当前用户")}环境变量“{name}”已存在，且值不同。是否覆盖？选择“否”将保留原值并继续安装。",
            "ja-JP" => $"{(record.AllUsers ? "システム" : "現在のユーザーの")}環境変数「{name}」には別の値が設定されています。上書きしますか？「いいえ」を選ぶと、現在の値を保持してインストールを続行します。",
            _ => $"The {(record.AllUsers ? "system" : "current user")} environment variable “{name}” has a different value. Overwrite it? Select No to keep the current value and continue installing."
        };
        return MessageBox(0, message, record.Name, YES_NO | WARNING | DEFAULT_NO | FOREGROUND) switch
        {
            YES => true,
            NO => false,
            _ => throw new IOException("Unable to confirm the environment variable change.")
        };
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessageTimeout(nint window, uint message, nuint data, string name, uint flags, uint timeout, out nuint result);

    internal static void BroadcastEnvironment() => SendMessageTimeout(0xffff, 0x1a, 0, "Environment", 2, 1000, out _);
}
