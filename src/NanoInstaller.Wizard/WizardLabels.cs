namespace NanoInstaller.Wizard;

internal sealed record WizardLabels(string Code)
{
    internal string Pick(string en, string zh, string ja) => Code switch
    {
        "zh-CN" => zh,
        "ja-JP" => ja,
        _ => en
    };

    public string Welcome => Pick("Welcome", "欢迎", "ようこそ");
    public string Options => Pick("Installation options", "安装选项", "インストール設定");
    public string License => Pick("License agreement", "许可协议", "使用許諾契約");
    public string LicenseUnavailable => Pick("Unable to read the license agreement.", "无法读取许可协议。", "使用許諾契約を読み込めません。");
    public string Accept => Pick("I accept the license agreement", "我接受许可协议", "使用許諾契約に同意する");
    public string Summary => Pick("Review", "确认安装", "確認");
    public string Progress => Pick("Installing", "正在安装", "インストール中");
    public string Finish => Pick("Finish", "完成", "完了");
    public string Done => Pick("Ready to use", "安装完成", "インストール完了");
    public string Next => Pick("Continue", "继续", "次へ");
    public string Back => Pick("Back", "上一步", "戻る");
    public string Cancel => Pick("Cancel", "取消", "キャンセル");
    public string Cancelled => Pick("Installation cancelled.", "已取消安装。", "インストールをキャンセルしました。");
    public string Stopping => Pick("Cancelling…", "正在取消…", "キャンセル中…");
    public string Retry => Pick("Retry", "重试", "再試行");
    public string Install => Pick("Install", "安装", "インストール");
    public string Upgrade => Pick("Update", "升级", "アップデート");
    public string Directory => Pick("Installation folder", "安装目录", "インストール先");
    public string Browse => Pick("Browse…", "浏览…", "参照…");
    public string CurrentUser => Pick("Only me", "仅当前用户", "現在のユーザーのみ");
    public string AllUsers => Pick("All users", "所有用户", "すべてのユーザー");
    public string Scope => Pick("Install for", "安装范围", "対象ユーザー");
    public string Desktop => Pick("Desktop shortcut", "桌面快捷方式", "デスクトップにショートカットを作成");
    public string Menu => Pick("Start menu shortcuts", "开始菜单快捷方式", "スタートメニューに追加");
    public string Shortcuts => Pick("Shortcuts", "快捷方式", "ショートカット");
    public string Components => Pick("Components", "组件", "コンポーネント");
    public string Tasks => Pick("Additional tasks", "附加任务", "追加タスク");
    public string Launch => Pick("Launch", "启动", "起動");
    public string InvalidDirectory => Pick("Choose an absolute folder path.", "请选择绝对目录路径。", "絶対パスを選択してください。");
    public string LowSpace => Pick("Insufficient free space.", "可用磁盘空间不足。", "ディスク容量が不足しています。");
    public string Required => Pick("Required", "需要", "必要");
    public string Available => Pick("Available", "可用", "空き容量");
    public string Preview => Pick("Preview", "预览", "プレビュー");
    public string PreviewMessage => Pick("Preview only. No files will be installed.", "预览模式，不会安装文件。", "プレビューです。ファイルはインストールされません。");
    public string Failure => Pick("Installation failed", "安装失败", "インストールに失敗しました");
    public string Step(string kind) => kind switch
    {
        "License" => License,
        "Options" => Options,
        "Summary" => Summary,
        "Progress" => Progress,
        "Finish" => Finish,
        _ => Welcome
    };
}
