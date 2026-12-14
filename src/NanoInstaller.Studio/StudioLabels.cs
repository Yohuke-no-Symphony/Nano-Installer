namespace NanoInstaller.Studio;

internal sealed partial record StudioLabels(string Language, LocalizationCatalog Catalog)
{
    internal StudioLabels(string language) : this(language, LocalizationService.Installed.Catalog)
    {
    }

    internal string Get(string key, string? fallback = null) => Catalog.Get(Language, key, fallback);
    internal string FormatText(string key, params object[] arguments) => string.Format(Get(key), arguments);
    internal string ControlName(string type) => Get("Controls." + type, type);

    public string SearchOutline => Get("Project.SearchOutline");
    public string ClearSearch => Get("Project.ClearSearch");
    public string NoMatches => Get("Project.NoMatches");
    public string SnapContainer => Get("Designer.SnapContainer");
    public string SnapControls => Get("Designer.SnapControls");
    public string SnapGrid => Get("Designer.SnapGrid");
    public string BrowseFile => Get("Studio.BrowseFile");
    public string BrowseFolder => Get("Studio.BrowseFolder");
    public string Untitled => Get("Studio.Untitled") + ".nsiw";
    public string Template => Get("Studio.Template");
    public string SaveTemplate => Get("Studio.SaveTemplate");
    public string ConvertLayout => Get("Studio.ConvertLayout");
    public string TemplateName => Get("Studio.TemplateName");
    public string Editor => Get("Studio.Editor");
    public string Settings => Get("Studio.Settings");
    public string Appearance => Get("Studio.Appearance");
    public string StudioTheme => Get("Studio.StudioTheme");
    public string PreviewTheme => Get("Studio.PreviewTheme");
    public string System => Get("Studio.System");
    public string MatchProject => Get("Studio.MatchProject");
    public string Light => Get("Studio.Light");
    public string Dark => Get("Studio.Dark");
    public string Projects => Get("Studio.Projects");
    public string ProjectDirectory => Get("Studio.ProjectDirectory");
    public string InvalidFolder => Get("Studio.InvalidFolder");
    public string InitialZoom => Get("Studio.InitialZoom");
    public string InitialSplit => Get("Studio.InitialSplit");
    public string InterfaceLanguage => Get("Studio.InterfaceLanguage");
    public string FileMenu => Get("Studio.FileMenu");
    public string EditMenu => Get("Studio.EditMenu");
    public string ViewMenu => Get("Studio.ViewMenu");
    public string WindowMenu => Get("Studio.WindowMenu");
    public string ResetLayout => Get("Studio.ResetLayout");
    public string CloseProject => Get("Studio.CloseProject");
    public string Quit => Get("Studio.Quit");
    public string NewProject => Get("Studio.NewProject");
    public string OpenProject => Get("Studio.OpenProject");
    public string Info => Get("Studio.Info");
    public string New => Get("Studio.New");
    public string Open => Get("Studio.Open");
    public string Save => Get("Studio.Save");
    public string SaveAs => Get("Studio.SaveAs");
    public string Undo => Get("Studio.Undo");
    public string Redo => Get("Studio.Redo");
    public string Preview => Get("Studio.Preview");
    public string Validate => Get("Studio.Validate");
    public string Build => Get("Studio.Build");
    public string Cancel => Get("Studio.Cancel");
    public string Project => Get("Studio.Project");
    public string Design => Get("Studio.Design");
    public string Source => Get("Studio.Source");
    public string Split => Get("Studio.Split");
    public string Format => Get("Studio.Format");
    public string Structure => Get("Studio.Structure");
    public string Toolbox => Get("Studio.Toolbox");
    public string Inspector => Get("Studio.Inspector");
    public string Diagnostics => Get("Studio.Diagnostics");
    public string Output => Get("Studio.Output");
    public string Files => Get("Studio.Files");
    public string Stats => Get("Studio.Stats");
    public string Add => Get("Studio.Add");
    public string Remove => Get("Studio.Remove");
    public string Close => Get("Studio.Close");
    public string Discard => Get("Studio.Discard");
    public string Unsaved => Get("Studio.Unsaved");
    public string Parsed => Get("Studio.Parsed");
    public string Valid => Get("Studio.Valid");
    public string Scanning => Get("Studio.Scanning");
    public string Payload => Get("Studio.Payload");
    public string Package => Get("Studio.Package");
    public string Directory => Get("Studio.Directory");
    public string Locate => Get("Studio.Locate");
    public string Name => Get("Studio.Name");
    public string Complete => Get("Studio.Complete");
    public string Invalid => Get("Studio.Invalid");
    public string Zoom => Get("Studio.Zoom");
    internal string FieldHeader(string group, StudioFieldCategory category) => category switch
    {
        StudioFieldCategory.General => Get("Category.General"),
        StudioFieldCategory.EntryPoints => Get("Category.EntryPoints"),
        StudioFieldCategory.Content when group == "Window" => Get("Category.WindowTitle"),
        StudioFieldCategory.Content when group == "Pages" => Get("Category.PageContent"),
        StudioFieldCategory.Content => Get("Category.Content"),
        StudioFieldCategory.Geometry when group is "Window" or "Styles" => Get("Category.Size"),
        StudioFieldCategory.Geometry => Get("Category.Geometry"),
        StudioFieldCategory.Arrangement => Get("Category.Arrangement"),
        StudioFieldCategory.Appearance => Appearance,
        StudioFieldCategory.Typography => Get("Category.Typography"),
        StudioFieldCategory.Behavior => Get("Category.Behavior"),
        StudioFieldCategory.Localization => Get("Category.Localization"),
        StudioFieldCategory.Other => Get("Category.Other"),
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    public string Title(string group) => group switch
    {
        "Files" => Files,
        "Output" => Output,
        _ => Get("Group." + group, group)
    };
}
