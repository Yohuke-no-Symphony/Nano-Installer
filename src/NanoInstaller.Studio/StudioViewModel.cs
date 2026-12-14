using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Compiler;
using NanoInstaller.Core;
using Avalonia.Platform;
using NanoInstaller.Dsl;
using NanoInstaller.Packaging;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

internal sealed partial class StudioViewModel : ObservableObject, IDisposable
{
    private readonly StudioDocument document = new("");
    private readonly Dictionary<(string Group, StudioFieldCategory Category), bool> fieldExpansion = new();
    private readonly string template = Path.Combine(AppContext.BaseDirectory, "templates", "Legacy.nsiw");
    private CancellationTokenSource? active;
    private string? projectPath;
    private StudioNode? selected;
    private StudioNode? fieldsOwner;
    private string pageId = "Welcome";
    private StudioPreferences preferences = StudioPreferences.Default;
    private string language = StudioPreferences.Default.EffectiveLanguage;
    private int previewMode;
    private bool hasProject;
    private int mode;
    private bool writingField;
    private int diagnosticLine = 1;
    private int diagnosticColumn = 1;
    private bool canLocateError;
    private long plannedBytes;
    private long actualBytes;
    private int change;
    private PreviewInventory? scan;

    [ObservableProperty]
    private ObservableCollection<string> output = [];

    [ObservableProperty]
    private StudioNode[] nodes = [];
    [ObservableProperty]
    private StudioField[] fields = [];
    [ObservableProperty]
    private StudioFieldGroup[] fieldGroups = [];
    [ObservableProperty]
    private string[] files = [];
    [ObservableProperty]
    private string newId = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticText))]
    private string diagnostic = "";
    [ObservableProperty]
    private int bottomTab;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Idle))]
    [NotifyPropertyChangedFor(nameof(CanUseProject), nameof(CanEdit))]
    private bool busy;
    [ObservableProperty]
    private double zoom = .8;
    [ObservableProperty]
    private bool split;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlert))]
    private string alert = "";

    public bool HasAlert => Alert.Length > 0;

    [RelayCommand]
    private void Dismiss() => Alert = "";

    internal StudioViewModel(bool startEmpty = false)
    {
        Designer = new(this, document);
        document.Changed += OnDocumentChanged;
        if (!startEmpty)
        {
            NewProject();
        }
    }

    internal Func<Task>? SettingsAction { get; set; }
    internal Func<Task>? CloseProjectAction { get; set; }
    internal Action<string>? PanelAction { get; set; }
    internal Action? ResetLayoutAction { get; set; }
    internal Action? QuitAction { get; set; }
    internal Action<string>? ChooseThemeAction { get; set; }
    internal StudioPreferences Preferences => preferences;
    public bool HasProject
    {
        get => hasProject;
        private set
        {
            if (SetProperty(ref hasProject, value))
            {
                OnPropertyChanged(nameof(Caption));
                OnPropertyChanged(nameof(CanEdit));
                OnPropertyChanged(nameof(CanUseProject));
            }
        }
    }
    public bool CanUseProject => HasProject && Idle;
    public string[] PreviewThemes => [Labels.MatchProject, Labels.Light, Labels.Dark];
    public int PreviewMode
    {
        get => previewMode;
        set
        {
            if (value is >= 0 and <= 2 && SetProperty(ref previewMode, value))
            {
                DesignChanged?.Invoke();
            }
        }
    }

    internal void ApplyPreferences(StudioPreferences value)
    {
        var old = preferences;
        preferences = value.Normalize();
        Language = preferences.EffectiveLanguage;
        if (!HasProject || old.Zoom != preferences.Zoom)
        {
            Zoom = preferences.Zoom;
        }
        if (!HasProject || old.Split != preferences.Split)
        {
            Split = preferences.Split;
        }
        OnPropertyChanged(nameof(SystemTheme));
        OnPropertyChanged(nameof(LightTheme));
        OnPropertyChanged(nameof(DarkTheme));
    }

    public bool SystemTheme => preferences.Theme == "System";
    public bool DarkTheme => preferences.Theme == "Dark";
    public bool LightTheme => preferences.Theme == "Light";

    [RelayCommand]
    private Task SettingsAsync() => SettingsAction?.Invoke() ?? Task.CompletedTask;

    [RelayCommand]
    private Task CloseProjectAsync() => CloseProjectAction?.Invoke() ?? Task.CompletedTask;

    [RelayCommand]
    private void OpenPanel(string id) => PanelAction?.Invoke(id);

    [RelayCommand]
    private void ResetLayout() => ResetLayoutAction?.Invoke();

    [RelayCommand]
    private void Quit() => QuitAction?.Invoke();

    [RelayCommand]
    private void ChooseTheme(string theme) => ChooseThemeAction?.Invoke(theme);

    [RelayCommand]
    private void SetMode(string name)
    {
        Mode = name switch
        {
            "Designer" => 1,
            "Source" => 2,
            _ => 0
        };
        PanelAction?.Invoke("Editor");
    }

    internal event Action? DesignChanged;
    internal event Action<int, int>? Navigate;
    internal event Action<WizardRequest>? Preview;
    internal Func<string, string, bool, Task<string?>>? PickInput { get; set; }
    internal Func<Task<string?>>? PickOutput { get; set; }
    internal Func<Task>? OpenAction { get; set; }
    internal Func<Task>? NewAction { get; set; }
    internal Func<bool, Task<bool>>? SaveAction { get; set; }
    internal bool Dirty => document.Dirty;
    internal string? ProjectPath => projectPath;
    internal string DirectoryPath => Path.GetDirectoryName(projectPath) ?? Environment.CurrentDirectory;
    internal string PageId => pageId;
    internal ScriptDocument? Script => document.Script;
    public DesignerActions Designer { get; }
    public bool UsesLayout => ProjectOutline.UsesLayout(Script);
    public bool ShowStates => IsDesigner && UsesLayout;
    public string[] Toolbox => UsesLayout ? [.. LayoutVocabulary.Controls] : ProjectOutline.Controls;
    public string[] StateNames => [Labels.Pick("Ready", "就绪", "準備完了"), Labels.Pick("Installing", "安装中", "インストール中"),
        Labels.Pick("Failed", "失败", "失敗"), Labels.Pick("Finished", "完成", "完了")];

    private int designState;
    public int DesignState
    {
        get => designState;
        set
        {
            if (value >= 0 && value < LayoutVocabulary.States.Count && SetProperty(ref designState, value))
            {
                DesignChanged?.Invoke();
            }
        }
    }

    private bool previousLayout;
    private bool sourceSelection;
    internal void SelectSourceLine(int line)
    {
        if (Script is not { } script || line < 1 || line > script.Lines.Count)
        {
            return;
        }
        var section = script.Lines[line - 1].Section;
        if (section.Length == 0 || Section.Equals(section, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        sourceSelection = true;
        try
        {
            Select(section);
        }
        finally
        {
            sourceSelection = false;
        }
    }

    public StudioLabels Labels => new(Language);
    public bool CanEdit => HasProject && document.CanEditVisually && !Busy;
    public bool CanUndo => document.CanUndo;
    public bool CanRedo => document.CanRedo;
    public bool CanLocateError
    {
        get => canLocateError;
        private set => SetProperty(ref canLocateError, value);
    }
    public bool Idle => !Busy;
    public string Caption => !HasProject ? "Nano Installer Studio" : $"{(Dirty ? "• " : "")}{Path.GetFileName(projectPath) ?? "Untitled.nsiw"}    —    Nano Installer Studio";
    public string Product => document.Script?.Get("Setup", "Name", "Nano Installer") ?? "Nano Installer";
    public string Section => Selected?.Section ?? "Setup";
    public string Group => ProjectOutline.Group(Section);
    public string SectionTitle => Labels.Title(Group);
    public ProjectProperty[] Overview =>
    [
        new(Labels.Name, Script?.Get("Setup", "Id") ?? ""),
        new(Labels.Pick("Version", "版本", "バージョン"), Script?.Get("Setup", "Version") ?? ""),
        new(Labels.Pick("Publisher", "发布者", "発行元"), Script?.Get("Setup", "Publisher") ?? ""),
        new(Labels.Pick("Entry point", "入口程序", "実行ファイル"), Script?.Get("Setup", "EntryPoint") ?? ""),
        new(Labels.Pick("Target", "目标平台", "対象プラットフォーム"), Script?.Get("Setup", "Architecture", "win-x64") ?? ""),
        new(Labels.Package, Script?.Get("Output", "FileName") ?? "")
    ];
    public bool IsConfig => Mode == 0;
    public bool IsDesigner => Mode == 1;
    public bool IsSource => Mode == 2;
    public bool ShowSource => IsSource || IsDesigner && Split;
    public bool ShowInspector => !IsConfig;
    public bool IsCollection => ProjectOutline.Multiple.Contains(Section);
    public string[] Children => IsCollection && Script is { } script ? [.. ProjectOutline.Items(script, Section)] : [];
    public bool CanAdd => !IsCollection && (ProjectOutline.Multiple.Contains(Group) || Group == "Variables");
    public bool CanDelete => Section.Contains('.') && !Designer.Locked && Script is { } script &&
        !DesignerHierarchy.IsRoot(script, Section) && !(Group == "Controls" && script.Get(Section, "Type") == "PageHost");
    public bool CanMove => Group is "Controls" or "Pages" && CanDelete;
    public string DiagnosticText => !string.IsNullOrEmpty(Diagnostic) ? Diagnostic :
        $"{Path.GetFileName(projectPath) ?? "Untitled.nsiw"}    ·    {Labels.Parsed}";
    public string Statistics => $"{Labels.Payload}   {Files.Length:N0}     {plannedBytes / 1048576d:N2} MiB          {Labels.Package}   {(actualBytes > 0 ? $"{actualBytes / 1048576d:N2} MiB" : "—")}";

    public string Language
    {
        get => language;
        set
        {
            if (value is not null && SetProperty(ref language, value))
            {
                RebuildOutline(Section);
                OnPropertyChanged(nameof(Labels));
                OnPropertyChanged(nameof(Overview));
                OnPropertyChanged(nameof(PreviewThemes));
                OnPropertyChanged(nameof(StateNames));
                OnPropertyChanged(nameof(DiagnosticText));
                OnPropertyChanged(nameof(Statistics));
                if (IsDesigner)
                {
                    DesignChanged?.Invoke();
                }
            }
        }
    }

    public int Mode
    {
        get => mode;
        set
        {
            if (value >= 0 && SetProperty(ref mode, value))
            {
                UpdateMode();
                if (IsDesigner && UsesLayout && Group is not ("Controls" or "Pages" or "Styles" or "Layout" or "Window"))
                {
                    Select("Pages." + pageId);
                }
                if (IsDesigner)
                {
                    DesignChanged?.Invoke();
                }
            }
        }
    }

    partial void OnSplitChanged(bool value) => UpdateMode();

    private void UpdateMode()
    {
        OnPropertyChanged(nameof(IsConfig));
        OnPropertyChanged(nameof(IsDesigner));
        OnPropertyChanged(nameof(IsSource));
        OnPropertyChanged(nameof(ShowSource));
        OnPropertyChanged(nameof(ShowInspector));
        OnPropertyChanged(nameof(ShowStates));
    }

    public StudioNode? Selected
    {
        get => selected;
        set
        {
            if (value is not null && SetProperty(ref selected, value))
            {
                RefreshSelection();
                if (IsSource && !sourceSelection)
                {
                    Locate();
                }
            }
        }
    }

    public string Source
    {
        get => document.Source;
        set => document.Edit(value ?? "");
    }

    private void OnDocumentChanged()
    {
        change++;
        if (document.Diagnostic is null && previousLayout != UsesLayout)
        {
            previousLayout = UsesLayout;
            pageId = Script?.Get("Layout", "StartPage", "Welcome") ?? "Welcome";
            Designer.Reset();
            OnPropertyChanged(nameof(Toolbox));
            OnPropertyChanged(nameof(UsesLayout));
            OnPropertyChanged(nameof(ShowStates));
        }
        scan = null;
        Files = [];
        plannedBytes = actualBytes = 0;
        OnPropertyChanged(nameof(Statistics));
        OnPropertyChanged(nameof(Source));
        OnPropertyChanged(nameof(Caption));
        OnPropertyChanged(nameof(DiagnosticText));
        OnPropertyChanged(nameof(Product));
        OnPropertyChanged(nameof(Overview));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        if (document.Diagnostic is { } error)
        {
            Report(error);
            return;
        }
        Diagnostic = "";
        CanLocateError = false;
        if (!writingField)
        {
            RebuildOutline(Section);
        }
        if (IsDesigner)
        {
            DesignChanged?.Invoke();
        }
    }

    private void RebuildOutline(string section)
    {
        if (!HasProject || Script is not { } script)
        {
            return;
        }
        var outline = ProjectOutline.Nodes(script, Labels);
        if (!Nodes.AsSpan().SequenceEqual(outline))
        {
            Nodes = outline;
        }
        var current = Nodes.FirstOrDefault(node => node.Section.Equals(section, StringComparison.OrdinalIgnoreCase)) ?? Nodes[0];
        if (!ReferenceEquals(selected, current))
        {
            selected = current;
            OnPropertyChanged(nameof(Selected));
        }
        RefreshSelection();
    }

    partial void OnFieldsChanged(StudioField[] value)
    {
        fieldsOwner = selected;
        FieldGroups = StudioFieldGroup.Create(Group, value, Labels, fieldExpansion);
    }

    private void RefreshFields(ScriptDocument script, string section, string group)
    {
        IEnumerable<string> keys = ProjectOutline.Multiple.Contains(section) ? [] : ProjectOutline.Fields(script, section);
        if (ReferenceEquals(fieldsOwner, selected) && keys.SequenceEqual(Fields.Select(field => field.Key)) &&
            Fields.All(field => field.Choices.SequenceEqual(ProjectOutline.EditorChoices(script, section, field.Key))))
        {
            foreach (var field in Fields)
            {
                field.UpdateValue(script.Get(section, field.Key));
            }
            return;
        }
        var labels = Labels;
        Fields = keys.Select(key => new StudioField(group, key, script.Get(section, key), ProjectOutline.EditorChoices(script, section, key),
            value => WriteField(section, key, value), () => GoTo(section, key),
            folder => PickInputAsync(group, key, folder), Select, labels)).ToArray();
    }

    private void RefreshSelection()
    {
        if (Script is not { } script)
        {
            return;
        }
        var section = Section;
        var group = Group;
        var previousPage = pageId;
        if (group == "Pages" && section.Contains('.'))
        {
            pageId = ProjectOutline.Id(section);
        }
        else if (group == "Controls" && section.Contains('.'))
        {
            pageId = DesignerHierarchy.PageFor(script, section, pageId);
        }
        if (!ProjectOutline.Items(script, "Pages").Any(page => ProjectOutline.Id(page).Equals(pageId, StringComparison.OrdinalIgnoreCase)))
        {
            pageId = ProjectOutline.Items(script, "Pages").Select(ProjectOutline.Id).FirstOrDefault() ?? "Welcome";
        }
        Designer.Refresh();
        RefreshFields(script, section, group);
        foreach (var name in new[] { nameof(Section), nameof(SectionTitle), nameof(Group), nameof(CanAdd), nameof(CanDelete), nameof(CanMove), nameof(IsCollection), nameof(Children) })
        {
            OnPropertyChanged(name);
        }
        if (pageId != previousPage && UsesLayout)
        {
            DesignState = script.Get("Pages." + pageId, "Type") switch
            {
                "Progress" => 1,
                "Finish" => 3,
                _ => 0
            };
        }
        if (pageId != previousPage && IsDesigner)
        {
            DesignChanged?.Invoke();
        }
    }

    private async Task<string?> PickInputAsync(string group, string key, bool folder)
    {
        if (PickInput is null)
        {
            return null;
        }
        try
        {
            var path = await PickInput(group, key, folder);
            if (path is null)
            {
                return null;
            }
            return (ProjectPath is null ? path : Path.GetRelativePath(DirectoryPath, path)).Replace(Path.DirectorySeparatorChar, '/');
        }
        catch (Exception error)
        {
            Report(error);
            return null;
        }
    }

    private void WriteField(string section, string key, string value)
    {
        try
        {
            if (!CanEdit || Script is not { } script || DesignerHierarchy.IsLocked(script, section))
            {
                return;
            }
            if (UsesLayout && ProjectOutline.Group(section) == "Controls" && key == "Scope")
            {
                if (value == "Shared" && script.Get(section, "Page") != "")
                {
                    Designer.Move(section, new(script.Get("Layout", "Root"), ""));
                }
                else if (value != "Shared" && script.Get(section, "Page") == "")
                {
                    Designer.Move(section, new("", pageId));
                }
                RebuildOutline(section);
                return;
            }
            if (UsesLayout && ProjectOutline.Group(section) == "Controls" && key is "Parent" or "Page")
            {
                var parent = key == "Parent" ? value : "";
                var page = key == "Page" ? value : parent.Length > 0 ? script.Get("Controls." + parent, "Page") : script.Get(section, "Page");
                Designer.Move(section, new(parent, page));
                RebuildOutline(section);
                return;
            }
            writingField = key is not ("Page" or "Parent" or "Order" or "Type" or "Visible" or "Locked" or "Scope" or "Action" or "OnPage");
            document.Set(section, key, value);
        }
        catch (Exception error) when (error is ScriptException or ArgumentException)
        {
            Report(error);
        }
        finally
        {
            writingField = false;
        }
    }

    internal void ApplyLayoutSource(string text)
    {
        if (!CanEdit)
        {
            return;
        }
        document.Edit(text);
        if (UsesLayout)
        {
            Select("Pages." + Script!.Get("Layout", "StartPage", pageId));
        }
    }

    internal void NewProject() => ReplaceDocument(null, File.ReadAllText(template));

    internal void ClearProject() => ReplaceDocument(null, null);

    internal async Task LoadAsync(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var source = await File.ReadAllTextAsync(fullPath, new System.Text.UTF8Encoding(false, true));
        ReplaceDocument(fullPath, source);
    }

    private void ReplaceDocument(string? path, string? source)
    {
        Mode = 0;
        Designer.Reset();
        DesignState = 0;
        projectPath = path;
        pageId = "Welcome";
        selected = null;
        Nodes = [];
        Fields = [];
        NewId = "";
        Output = [];
        BottomTab = 0;
        PreviewMode = 0;
        Zoom = preferences.Zoom;
        Split = preferences.Split;
        HasProject = source != null;
        document.Reset(source ?? "");
        if (Script is { } loaded)
        {
            pageId = loaded.Get("Layout", "StartPage", pageId);
        }
        if (!document.CanEditVisually)
        {
            Mode = 2;
        }
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(Section));
        OnPropertyChanged(nameof(Caption));
    }

    internal async Task WriteAsync(string path)
    {
        path = Path.GetFullPath(path);
        var text = Source;
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text);
            File.Move(temporary, path, true);
            projectPath = path;
            document.MarkSaved(text);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    [RelayCommand]
    private Task NewAsync() => NewAction?.Invoke() ?? Task.CompletedTask;
    [RelayCommand]
    private Task OpenAsync() => OpenAction?.Invoke() ?? Task.CompletedTask;
    [RelayCommand]
    private Task SaveAsync() => SaveAction?.Invoke(false) ?? Task.FromResult(false);
    [RelayCommand]
    private Task SaveAsAsync() => SaveAction?.Invoke(true) ?? Task.FromResult(false);
    [RelayCommand]
    private void Undo() => document.Undo();
    [RelayCommand]
    private void Redo() => document.Redo();
    [RelayCommand]
    private void Format()
    {
        if (Script is { } script)
        {
            document.Edit(script.Format());
        }
    }

    [RelayCommand]
    internal void Locate() => GoTo(Section, null);

    private void GoTo(string section, string? key)
    {
        if (Script?.Find(section, key) is { } line)
        {
            Mode = 2;
            PanelAction?.Invoke("Editor");
            Navigate?.Invoke(line.Line, line.Column);
        }
    }

    [RelayCommand]
    private void LocateError()
    {
        Mode = 2;
        PanelAction?.Invoke("Editor");
        Navigate?.Invoke(diagnosticLine, diagnosticColumn);
    }

    [RelayCommand]
    internal void Add()
    {
        if (!(CanAdd || IsCollection) || Script is not { } script || !CanEdit)
        {
            return;
        }
        var id = NewId.Trim();
        var group = Group;
        if (id.Length == 0)
        {
            id = UniqueId(script, group, group == "Pages" ? "Page" : "Item");
        }
        var section = group + "." + id;
        try
        {
            if (group == "Variables")
            {
                if (script.Find("Variables", id) is not null)
                {
                    throw new ArgumentException($"Duplicate variable {id}");
                }
                document.Set("Variables", id, "build:string:");
            }
            else
            {
                if (script.Find(section) is not null)
                {
                    throw new ArgumentException($"Duplicate section {section}");
                }
                var (key, initial) = group switch
                {
                    "Styles" => ("FontSize", "14"),
                    "Pages" when UsesLayout => ("Type", "Custom"),
                    "Pages" => ("Type", ProjectOutline.Pages.FirstOrDefault(kind => !ProjectOutline.Items(script, group)
                        .Any(sectionName => script.Get(sectionName, "Type") == kind)) ?? "Options"),
                    "Controls" => ("Type", "Text"),
                    "Actions" => ("Type", "Launch"),
                    "Directories" => ("Path", id),
                    "Files" => ("Source", "publish"),
                    "Shortcuts" => ("Location", "StartMenu"),
                    "Registry" => ("Key", @"Software\" + id),
                    _ => ("Name", id)
                };
                document.Modify(copy =>
                {
                    copy.Set(section, key, initial);
                    if (group == "Controls")
                    {
                        copy.Set(section, "Page", pageId);
                    }
                });
                Select(section);
            }
            NewId = "";
        }
        catch (Exception error) when (error is ArgumentException or ScriptException)
        {
            Report(error);
        }
    }

    private static string UniqueId(ScriptDocument script, string group, string prefix)
    {
        var number = 1;
        while (script.Find(group + "." + prefix + number) is not null || script.Find(group, prefix + number) is not null)
        {
            number++;
        }
        return prefix + number;
    }

    [RelayCommand]
    internal void Select(string section) => Selected = Nodes.FirstOrDefault(item => item.Section.Equals(section, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    private void AddControl(string type)
    {
        if (UsesLayout)
        {
            AddControl(type, Designer.InsertionTarget());
            return;
        }
        AddControlAt(type, 12, 12 + 45 * (Script is null ? 0 :
            ProjectOutline.Items(Script, "Controls").Count(item => Script.Get(item, "Page") == pageId)));
    }

    internal void AddControlAt(string type, int x, int y, string? parent = null)
    {
        var page = parent == null ? pageId : Script?.Get("Controls." + parent, "Page", pageId) ?? pageId;
        AddControl(type, new(parent ?? "", page, x, y));
    }

    internal void AddControl(string type, DesignerTarget target)
    {
        if (!CanEdit || Script is not { } script || !Toolbox.Contains(type) || !DesignerHierarchy.Accepts(script, target))
        {
            return;
        }
        if (type == "PageHost" && (target.Page.Length != 0 ||
            ProjectOutline.Items(script, "Controls").Any(item => script.Get(item, "Type") == "PageHost")))
        {
            Alert = Labels.Pick("A single page host belongs in the shared layout.", "共享布局仅允许一个页面容器。", "共有レイアウトにはページホストを 1 つだけ配置できます。");
            return;
        }
        var section = "Controls." + UniqueId(script, "Controls", type);
        document.Modify(copy =>
        {
            copy.Set(section, "Type", type);
            var container = LayoutVocabulary.Containers.Contains(type);
            copy.Set(section, "Width", container || type == "DirectoryPicker" ? "360" : "180");
            copy.Set(section, "Height", container || type is "ComponentList" or "Summary" or "LicenseViewer" or "StepList" ? "120" : "38");
            DesignerHierarchy.Place(copy, section, target);
            if (type is "Button" or "Text" or "CheckBox" or "RadioButton")
            {
                copy.Set(section, "Text", type);
            }
            if (type == "Button")
            {
                copy.Set(section, "Action", "Next");
            }
            if (type == "Icon")
            {
                copy.Set(section, "Source", "Info");
            }
            if (type == "Image" && UsesLayout)
            {
                copy.Set(section, "Binding", "Logo");
            }
            if (type == "ComboBox")
            {
                copy.Set(section, "Items", "A,B");
            }
        });
        Select(section);
    }

    internal void MoveTo(string id, int x, int y)
    {
        var section = "Controls." + id;
        if (Script is { } script && Designer.CanMove(section))
        {
            Designer.Move(section, DesignerTarget.Current(script, section) with { X = x, Y = y });
        }
    }

    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (!CanEdit || !CanDelete || Script is not { } script)
        {
            return;
        }
        var section = Section;
        var remove = DesignerHierarchy.Subtree(script, section);
        if (Group == "Styles" && ProjectOutline.Items(script, "Controls").Any(item =>
            script.Get(item, "Style").Equals(ProjectOutline.Id(section), StringComparison.OrdinalIgnoreCase)))
        {
            Alert = Labels.Pick("Remove this style from the controls that use it first.", "请先解除控件对该样式的引用。", "先にこのスタイルを使うコントロールの参照を解除してください。");
            return;
        }
        if (remove.Skip(1).Any(item => DesignerHierarchy.IsLocked(script, item) || DesignerHierarchy.IsRoot(script, item) || script.Get(item, "Type") == "PageHost"))
        {
            Alert = Labels.Pick("This group contains a protected control.", "此组含锁定控件或页面容器，无法删除。", "保護されたコントロールが含まれています。");
            return;
        }
        var affected = new List<string>(remove);
        if (Group == "Pages" && UsesLayout)
        {
            var id = ProjectOutline.Id(section);
            var excluded = new HashSet<string>(remove, StringComparer.OrdinalIgnoreCase);
            foreach (var other in script.Sections.Where(item => !excluded.Contains(item)))
            {
                if (script.Get(other, "Next").Equals(id, StringComparison.OrdinalIgnoreCase))
                {
                    affected.Add(other + ".Next");
                }
                if (script.Get(other, "Action") == "GoTo" && script.Get(other, "Target").Equals(id, StringComparison.OrdinalIgnoreCase))
                {
                    affected.Add(other + ".Action / Target");
                }
            }
        }
        if (affected.Count > 1 && (Designer.ConfirmDelete == null || !await Designer.ConfirmDelete(affected.ToArray())))
        {
            return;
        }
        if (Script != script || !CanEdit)
        {
            return;
        }
        var parent = script.Get(section, "Parent");
        var page = script.Get(section, "Page");
        document.Modify(copy =>
        {
            foreach (var item in remove)
            {
                copy.Remove(item);
            }
            if (Group == "Pages" && UsesLayout)
            {
                var oldPage = ProjectOutline.Id(section);
                if (copy.Get("Layout", "StartPage").Equals(oldPage, StringComparison.OrdinalIgnoreCase))
                {
                    var first = ProjectOutline.Items(copy, "Pages").FirstOrDefault(candidate =>
                        copy.Get(candidate, "Type") is not ("Finish" or "Progress"));
                    if (first != null)
                    {
                        copy.Set("Layout", "StartPage", ProjectOutline.Id(first));
                    }
                    else
                    {
                        copy.Remove("Layout", "StartPage");
                    }
                }
                foreach (var other in ProjectOutline.Items(copy, "Pages"))
                {
                    if (copy.Get(other, "Next").Equals(oldPage, StringComparison.OrdinalIgnoreCase))
                    {
                        copy.Remove(other, "Next");
                    }
                }
                foreach (var button in ProjectOutline.Items(copy, "Controls"))
                {
                    if (copy.Get(button, "Action") == "GoTo" && copy.Get(button, "Target").Equals(oldPage, StringComparison.OrdinalIgnoreCase))
                    {
                        copy.Remove(button, "Action");
                        copy.Remove(button, "Target");
                    }
                }
            }
        });
        Select(parent.Length > 0 ? "Controls." + parent : page.Length > 0 ? "Pages." + page : ProjectOutline.Group(section));
    }

    [RelayCommand]
    private void MoveUp() => MoveBy(-1);
    [RelayCommand]
    private void MoveDown() => MoveBy(1);

    private void MoveBy(int direction)
    {
        if (Script is not { } script || !CanMove)
        {
            return;
        }
        var siblings = Siblings(script, Section);
        var index = siblings.IndexOf(Section);
        if (index >= 0 && index + direction >= 0 && index + direction < siblings.Count)
        {
            MoveBefore(Section, siblings[index + direction]);
        }
    }

    private static List<string> Siblings(ScriptDocument script, string section) => ProjectOutline.Items(script, ProjectOutline.Group(section))
        .Where(item => script.Get(item, "Parent") == script.Get(section, "Parent") && script.Get(item, "Page") == script.Get(section, "Page")).ToList();

    internal void MoveBefore(string section, string target)
    {
        if (!Designer.CanMove(section) || Script is not { } script || section == target || ProjectOutline.Group(section) is not ("Controls" or "Pages"))
        {
            return;
        }
        var siblings = Siblings(script, section);
        var index = siblings.IndexOf(target);
        if (index < 0 || !siblings.Remove(section))
        {
            return;
        }
        siblings.Insert(index, section);
        document.Modify(copy =>
        {
            for (var order = 0; order < siblings.Count; order++)
            {
                DesignerHierarchy.SetNumber(copy, siblings[order], "Order", order + 1);
            }
        });
        Select(section);
    }

    internal WizardRequest? CreatePreview(bool design = false)
    {
        try
        {
            var input = design ? ProjectCompiler.CompileDesign(Source, DirectoryPath)
                : ProjectCompiler.CompileText(Source, DirectoryPath, scanFiles: false);
            var setup = input.Plan;
            if (PreviewMode != 0)
            {
                setup.Theme["Mode"] = PreviewMode == 1 ? "Light" : "Dark";
            }
            var all = setup.Get("Scope") == "AllUsers";
            var directory = (all ? @"C:\Program Files\" : @"C:\Users\User\AppData\Local\Programs\") + setup.Get("DirectoryName", setup.Get("Name"));
            var options = new WizardOptions(directory, all, bool.Parse(setup.Get("DesktopShortcut", "false")),
                bool.Parse(setup.Get("LaunchApplication", "true")), bool.Parse(setup.Get("StartMenuShortcut", "true")),
                Language: setup.Languages.GetValueOrDefault("Default", Language));
            var revision = change;
            var snapshot = scan;
            var labels = Labels;
            return new(setup, options, IsPreview: true,
                Resources: input.Resources.ToDictionary(item => item.TargetPath, item => item.SourcePath, StringComparer.OrdinalIgnoreCase),
                BaseDirectory: DirectoryPath, OpenDefaultLogo: () => AssetLoader.Open(new("avares://NanoInstaller.Studio/Assets/NanoInstaller.png")),
                Simulate: async (choices, token) =>
                {
                    var lines = await Task.Run(() =>
                    {
                        var inventory = snapshot ?? PreviewInventory.FromDeclarations(setup, token);
                        var state = inventory.Simulate(setup, choices, token);
                        return new ObservableCollection<string>(state.Describe(labels, snapshot is not null));
                    }, token);
                    token.ThrowIfCancellationRequested();
                    if (revision == change)
                    {
                        Output = lines;
                        BottomTab = 1;
                    }
                });
        }
        catch (Exception error)
        {
            Report(error);
            return null;
        }
    }

    [RelayCommand]
    private void ShowPreview()
    {
        if (CreatePreview() is { } request)
        {
            Preview?.Invoke(request);
        }
        else
        {
            PanelAction?.Invoke("Output");
        }
    }

    [RelayCommand]
    private Task ValidateAsync() => ScanAsync(false);

    [RelayCommand]
    private Task BuildAsync() => ScanAsync(true);

    [RelayCommand]
    private void Cancel() => active?.Cancel();

    private async Task ScanAsync(bool package)
    {
        if (!CanUseProject)
        {
            return;
        }
        using var cts = new CancellationTokenSource();
        active = cts;
        Busy = true;
        OnPropertyChanged(nameof(CanEdit));
        try
        {
            var outputDirectory = package && PickOutput is not null ? await PickOutput() : null;
            if (package && string.IsNullOrEmpty(outputDirectory))
            {
                return;
            }
            var directory = DirectoryPath;
            var source = Source;
            var revision = change;
            Output.Clear();
            PanelAction?.Invoke("Output");
            Output.Add(Labels.Scanning);
            BottomTab = 1;
            var (input, entries, total, inventory) = await Task.Run(() =>
            {
                var build = ProjectCompiler.CompileText(source, directory);
                var list = new List<string>();
                var payload = new List<PackageFile>();
                long size = 0;
                foreach (var file in build.Files)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    var length = new FileInfo(file.SourcePath).Length;
                    size += length;
                    payload.Add(new(file.TargetPath, length, "", file.Component, file.Condition));
                    list.Add($"{file.TargetPath}    {length / 1024d:N1} KiB");
                }
                return (build, list.ToArray(), size, new PreviewInventory([.. payload], build.Plan.Directories));
            }, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (revision != change)
            {
                return;
            }
            scan = inventory;
            Files = entries;
            plannedBytes = total;
            actualBytes = 0;
            OnPropertyChanged(nameof(Statistics));
            Output.Add(Statistics);
            if (package)
            {
                var progress = new Progress<string>(message => Output.Add(message));
                var path = await Task.Run(() => PackageBuilder.Build(input, outputDirectory!, progress: progress, cancellationToken: cts.Token), cts.Token);
                actualBytes = new FileInfo(path).Length;
                Output.Add(path);
                OnPropertyChanged(nameof(Statistics));
            }
            Diagnostic = Labels.Valid;
            CanLocateError = false;
            Output.Add(Labels.Valid);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Output.Add(Labels.Cancel);
        }
        catch (Exception error)
        {
            Report(error);
        }
        finally
        {
            Busy = false;
            active = null;
            OnPropertyChanged(nameof(CanEdit));
        }
    }

    internal void Report(Exception error)
    {
        Diagnostic = error.Message;
        CanLocateError = error is ScriptException;
        diagnosticLine = (error as ScriptException)?.Line ?? 1;
        diagnosticColumn = (error as ScriptException)?.Column ?? 1;
        BottomTab = 0;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        active?.Cancel();
        document.Changed -= OnDocumentChanged;
    }
}
