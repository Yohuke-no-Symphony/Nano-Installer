using NanoInstaller.Engine;
using NanoInstaller.Wizard;

namespace NanoInstaller.Setup;

internal sealed class WizardReporter(IProgress<WizardProgress> progress, string? language) : IProgress<InstallProgress>
{
    /// <inheritdoc />
    public void Report(InstallProgress value)
    {
        var text = (language, value.Phase) switch
        {
            ("zh-CN", "Prerequisite") => $"正在安装依赖 {value.Item}",
            ("ja-JP", "Prerequisite") => $"前提ソフトウェア {value.Item} をインストールしています",
            (_, "Prerequisite") => $"Installing prerequisite {value.Item}",
            ("zh-CN", "Extracting") => "正在解压并校验文件",
            ("zh-CN", "BackingUp") => "正在备份原安装",
            ("zh-CN", "Installing") => "正在安装",
            ("zh-CN", _) => "安装完成",
            ("ja-JP", "Extracting") => "ファイルを展開して検証しています",
            ("ja-JP", "BackingUp") => "バックアップを作成しています",
            ("ja-JP", "Installing") => "インストールしています",
            ("ja-JP", _) => "インストール完了",
            (_, "Extracting") => "Extracting and verifying files",
            (_, "BackingUp") => "Backing up the previous installation",
            (_, "Installing") => "Installing",
            _ => "Installation complete"
        };
        progress.Report(new(value.Fraction, text));
    }
}
