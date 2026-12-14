namespace NanoInstaller.Studio;

internal sealed record StudioLabels(string Language)
{
    internal string Pick(string en, string zh, string ja) => Language switch
    {
        "zh-CN" => zh,
        "ja-JP" => ja,
        _ => en
    };

    public string Template => Pick("Layout template", "界面模板", "レイアウトテンプレート");
    public string SaveTemplate => Pick("Save layout as template…", "将界面另存为模板…", "レイアウトをテンプレートとして保存…");
    public string ConvertLayout => Pick("Convert to editable layout", "转换为可编辑界面", "編集可能なレイアウトに変換");
    public string TemplateName => Pick("Template name", "模板名称", "テンプレート名");
    public string Editor => Pick("Editor", "编辑器", "エディター");
    public string Settings => Pick("Settings", "设置", "設定");
    public string Appearance => Pick("Appearance", "外观", "外観");
    public string StudioTheme => Pick("Studio theme", "工作台主题", "ワークベンチのテーマ");
    public string PreviewTheme => Pick("Preview theme", "预览主题", "プレビューテーマ");
    public string System => Pick("Follow system", "跟随系统", "システムに合わせる");
    public string MatchProject => Pick("Use project theme", "跟随工程", "プロジェクトに合わせる");
    public string Light => Pick("Light", "浅色", "ライト");
    public string Dark => Pick("Dark", "深色", "ダーク");
    public string Projects => Pick("Projects", "工程", "プロジェクト");
    public string ProjectDirectory => Pick("Default project folder", "默认工程目录", "既定のプロジェクトフォルダー");
    public string InvalidFolder => Pick("Choose an existing folder.", "请选择已存在的文件夹。", "既存のフォルダーを選択してください。");
    public string InitialZoom => Pick("Default canvas zoom", "默认画布缩放", "既定のズーム");
    public string InitialSplit => Pick("Show source beside the designer by default", "默认在设计器旁显示源码", "既定でデザイナーとソースを並べる");
    public string InterfaceLanguage => Pick("Interface language", "界面语言", "表示言語");
    public string FileMenu => Pick("File", "文件", "ファイル");
    public string EditMenu => Pick("Edit", "编辑", "編集");
    public string ViewMenu => Pick("View", "视图", "表示");
    public string WindowMenu => Pick("Window", "窗口", "ウィンドウ");
    public string ResetLayout => Pick("Reset layout", "恢复默认布局", "レイアウトをリセット");
    public string CloseProject => Pick("Close project", "关闭工程", "プロジェクトを閉じる");
    public string Quit => Pick("Quit", "退出", "終了");
    public string NewProject => Pick("New project…", "新建工程…", "新規プロジェクト…");
    public string OpenProject => Pick("Open project…", "打开工程…", "プロジェクトを開く…");
    public string Info => Pick("Information", "信息", "情報");
    public string New => Pick("New", "新建", "新規");
    public string Open => Pick("Open", "打开", "開く");
    public string Save => Pick("Save", "保存", "保存");
    public string SaveAs => Pick("Save as", "另存为", "名前を付けて保存");
    public string Undo => Pick("Undo", "撤销", "元に戻す");
    public string Redo => Pick("Redo", "重做", "やり直す");
    public string Preview => Pick("Preview", "预览", "プレビュー");
    public string Validate => Pick("Validate", "校验", "検証");
    public string Build => Pick("Build", "构建", "ビルド");
    public string Cancel => Pick("Cancel", "取消", "キャンセル");
    public string Project => Pick("Configuration", "配置", "設定");
    public string Design => Pick("Designer", "设计", "デザイン");
    public string Source => Pick("Source", "源码", "ソース");
    public string Split => Pick("Split", "分栏", "分割");
    public string Format => Pick("Format", "格式化", "整形");
    public string Structure => Pick("Project", "项目结构", "プロジェクト");
    public string Toolbox => Pick("Controls", "控件箱", "コントロール");
    public string Inspector => Pick("Properties", "属性", "プロパティ");
    public string Diagnostics => Pick("Diagnostics", "诊断", "診断");
    public string Output => Pick("Output", "输出", "出力");
    public string Files => Pick("File list", "文件清单", "ファイル一覧");
    public string Stats => Pick("Package size", "体积统计", "サイズ");
    public string Add => Pick("Add", "添加", "追加");
    public string Remove => Pick("Delete", "删除", "削除");
    public string Close => Pick("Close", "关闭", "閉じる");
    public string Discard => Pick("Discard", "放弃更改", "破棄");
    public string Unsaved => Pick("Save changes before closing the project?", "关闭项目前保存更改吗？", "変更を保存しますか？");
    public string Parsed => Pick("No syntax errors", "未发现语法错误", "構文エラーなし");
    public string Valid => Pick("Validation passed", "校验通过", "検証に成功しました");
    public string Scanning => Pick("Scanning files…", "正在扫描文件…", "ファイルを確認中…");
    public string Payload => Pick("Source files", "源文件", "元ファイル");
    public string Package => Pick("Installer", "安装包", "インストーラー");
    public string Directory => Pick("Output folder", "输出目录", "出力先");
    public string Locate => Pick("Go to source", "定位源码", "ソースを表示");
    public string Name => Pick("Identifier", "标识符", "識別子");
    public string Complete => Pick("Complete", "补全", "補完");
    public string Invalid => Pick("Fix source syntax to resume visual editing.", "修正源码语法后即可继续可视化编辑。", "構文エラーを修正してください。");
    public string Zoom => Pick("Zoom", "缩放", "ズーム");
    internal string FieldHeader(string group, StudioFieldCategory category) => category switch
    {
        StudioFieldCategory.General => Pick("General", "基本设置", "基本設定"),
        StudioFieldCategory.EntryPoints => Pick("Layout entry points", "布局入口", "レイアウトの開始位置"),
        StudioFieldCategory.Content when group == "Window" => Pick("Window title & icon", "标题与图标", "タイトルとアイコン"),
        StudioFieldCategory.Content when group == "Pages" => Pick("Page content", "页面内容", "ページ内容"),
        StudioFieldCategory.Content => Pick("Content & binding", "内容与绑定", "内容とバインド"),
        StudioFieldCategory.Geometry when group is "Window" or "Styles" => Pick("Size", "尺寸", "サイズ"),
        StudioFieldCategory.Geometry => Pick("Position & size", "位置与尺寸", "位置とサイズ"),
        StudioFieldCategory.Arrangement => Pick("Layout & spacing", "排列与间距", "配置と間隔"),
        StudioFieldCategory.Appearance => Appearance,
        StudioFieldCategory.Typography => Pick("Typography", "文字排版", "文字組み"),
        StudioFieldCategory.Behavior => Pick("Behavior & state", "行为与状态", "動作と状態"),
        StudioFieldCategory.Localization => Pick("Translations", "多语言文本", "翻訳"),
        StudioFieldCategory.Other => Pick("Other", "其他", "その他"),
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    public string Title(string group) => group switch
    {
        "Setup" => Pick("Product", "产品信息", "製品情報"),
        "Files" => Files,
        "Components" => Pick("Components", "组件", "コンポーネント"),
        "Variables" => Pick("Variables", "变量", "変数"),
        "Theme" => Pick("Theme", "主题", "テーマ"),
        "Languages" => Pick("Languages", "语言", "言語"),
        "Upgrade" => Pick("Upgrade", "升级", "アップデート"),
        "Output" => Output,
        "Signing" => Pick("Signing", "签名", "署名"),
        "Uninstall" => Pick("Uninstall", "卸载", "アンインストール"),
        "Pages" => Pick("Pages", "页面", "ページ"),
        "Controls" => Toolbox,
        "Tasks" => Pick("Tasks", "任务", "タスク"),
        "Shortcuts" => Pick("Shortcuts", "快捷方式", "ショートカット"),
        "Actions" => Pick("Actions", "操作", "アクション"),
        "Registry" => Pick("Registry", "注册表", "レジストリ"),
        "Directories" => Pick("Directories", "目录", "フォルダー"),
        _ => group
    };
}
