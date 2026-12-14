namespace NanoInstaller.Studio;

internal sealed record StartupLabels(StudioLabels Studio)
{
    public string Recent => Studio.Pick("Recent projects", "最近工程", "最近のプロジェクト");
    public string Search => Studio.Pick("Search projects", "搜索工程", "プロジェクトを検索");
    public string NoProjects => Studio.Pick("No recent projects", "暂无最近工程", "最近のプロジェクトはありません");
    public string NoResults => Studio.Pick("No matching projects", "找不到匹配的工程", "一致するプロジェクトはありません");
    public string Unavailable => Studio.Pick("File unavailable", "文件不可用", "ファイルが見つかりません");
    public string Remove => Studio.Pick("Remove from recent projects", "从最近工程中移除", "履歴から削除");
    public string HistoryError => Studio.Pick("Recent projects could not be synced with the local file.",
        "最近工程记录无法读取或保存。", "履歴を読み込めないか、保存できません。");
    public string NewProject => Studio.Pick("New project", "新建工程", "新規プロジェクト");
    public string Create => Studio.Pick("Create project", "创建工程", "作成");
    public string Name => Studio.Pick("Application name", "应用名称", "アプリ名");
    public string Id => Studio.Pick("Application ID", "应用 ID", "アプリ ID");
    public string Publisher => Studio.Pick("Publisher", "发布者", "発行元");
    public string Entry => Studio.Pick("Executable", "入口程序", "実行ファイル");
    public string Location => Studio.Pick("Project folder", "工程目录", "プロジェクトフォルダー");
    public string Payload => Studio.Pick("Application folder (optional)", "应用文件目录（可选）", "アプリのフォルダー（任意）");
    public string PickExecutable => Studio.Pick("Choose executable", "选择入口程序", "実行ファイルを選択");
    public string Conflict => Studio.Pick("This project already exists. Change the ID or project folder.",
        "同名工程已存在，请更改应用 ID 或工程目录。", "同名のプロジェクトがあります。アプリ ID またはフォルダーを変更してください。");
    public string BadId => Studio.Pick("Start the ID with a letter or digit. Only A–Z, a–z, 0–9, dots, dashes and underscores are allowed.",
        "应用 ID 须以英文字母或数字开头，可包含英文句点、连字符和下划线。", "アプリ ID は半角英数字で始め、半角英数字と . - _ のみを使用してください。");
    public string BadFolder => Studio.Pick("Enter an absolute project folder path.", "请输入工程目录的绝对路径。", "プロジェクトフォルダーの絶対パスを入力してください。");
    public string BadEntry => Studio.Pick("Use an .exe path relative to the application folder.",
        "请输入相对于应用文件目录的 .exe 路径。", "アプリのフォルダーからの相対パスで .exe ファイルを指定してください。");
    public string Failed => Studio.Pick("Cannot create the project.", "无法创建工程。", "プロジェクトを作成できません。");
}
