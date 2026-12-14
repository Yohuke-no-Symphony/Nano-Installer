using System.Runtime.InteropServices;
using NanoInstaller.Engine;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Uninstall;

internal sealed partial class UninstallDialog(string name, UninstallSession session)
{
    private const int REMOVE_BUTTON = 100;
    private const int CANCEL_BUTTON = 2;
    private const uint ALLOW_DIALOG_CANCELLATION = 0x0008;

    internal unsafe UninstallChoice Confirm(IReadOnlyList<string> paths)
    {
        var (question, remove, cancel, warning) = session.Language switch
        {
            "zh-CN" => ($"确定卸载 {name}？", "卸载", "取消", "勾选下方选项会永久删除以下目录及其全部内容。"),
            "ja-JP" => ($"{name} をアンインストールしますか？", "アンインストール", "キャンセル",
                "下の項目にチェックを入れると、次のフォルダーとその内容が完全に削除されます。"),
            _ => ($"Uninstall {name}?", "Uninstall", "Cancel",
                "Selecting the checkbox permanently deletes the following folders and their contents.")
        };
        var details = paths.Count == 0 ? null : string.Join(Environment.NewLine, [warning, "", .. paths]);
        var label = paths.Count == 0 ? null : session.CleanupLabel;
        fixed (char* title = name, instruction = question, content = details, verification = label,
               removeText = remove, cancelText = cancel)
        {
            var buttons = stackalloc TaskDialogButton[2];
            buttons[0] = new() { Id = REMOVE_BUTTON, Text = removeText };
            buttons[1] = new() { Id = CANCEL_BUTTON, Text = cancelText };
            TaskDialogConfig config = new()
            {
                Size = (uint)sizeof(TaskDialogConfig),
                Flags = ALLOW_DIALOG_CANCELLATION,
                Title = title,
                Instruction = instruction,
                Content = content,
                ButtonCount = 2,
                Buttons = buttons,
                DefaultButton = CANCEL_BUTTON,
                VerificationText = verification
            };
            Marshal.ThrowExceptionForHR(TaskDialogIndirect(in config, out var button, 0, out var selected));
            if (button != REMOVE_BUTTON)
            {
                return UninstallChoice.Cancel;
            }
            return selected != 0 && label != null ? UninstallChoice.RemoveData : UninstallChoice.KeepData;
        }
    }

    internal void Warn(string details)
    {
        var message = session.Language switch
        {
            "zh-CN" => $"{name} 已卸载，以下目录未能完全清理。",
            "ja-JP" => $"{name} をアンインストールしましたが、次のフォルダーを完全には削除できませんでした。",
            _ => $"{name} was uninstalled. Some data could not be removed from this folder."
        };
        WindowsAccess.ShowWarning(name, $"{message}{Environment.NewLine}{Environment.NewLine}{details}");
    }

    [LibraryImport("comctl32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int TaskDialogIndirect(in TaskDialogConfig config, out int button, nint radio, out int selected);
}
