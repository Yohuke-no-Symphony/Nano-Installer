namespace NanoInstaller.Core;

/// <summary>Defines the statically registered controls and allowed commands of layout version 2.</summary>
public static class LayoutVocabulary
{
    public const int VERSION = 2;
    public static IReadOnlyList<string> Containers { get; } =
        ["Grid", "StackPanel", "Border", "Canvas", "WrapPanel", "DockPanel", "ScrollViewer"];
    public static IReadOnlyList<string> Controls { get; } =
    [
        "Grid", "StackPanel", "Border", "Image", "Text", "Button", "RadioButton", "CheckBox",
        "TextBox", "DirectoryPicker", "ProgressBar", "ComponentList", "WrapPanel", "DockPanel", "Canvas",
        "ScrollViewer", "PageHost", "Icon", "Separator", "Spacer", "ComboBox", "ScopeSelector", "TaskList",
        "ShortcutOptions", "StepList", "LanguageSelector", "StatusText", "ErrorText", "Summary", "LicenseViewer", "DiskSpace"
    ];
    public static IReadOnlyList<string> Actions { get; } =
        ["Next", "Back", "Cancel", "Browse", "Install", "Finish", "Retry", "GoTo", "Toggle"];
    public static IReadOnlyList<string> States { get; } = ["Ready", "Installing", "Failed", "Finished"];
    public static IReadOnlyList<string> Pages { get; } =
        ["Welcome", "Options", "License", "Summary", "Progress", "Finish", "Custom"];
    public static IReadOnlyList<string> StyleProperties { get; } =
    [
        "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "HorizontalAlignment",
        "VerticalAlignment", "Margin", "Padding", "Spacing", "FontSize", "FontFamily", "FontWeight", "Background",
        "Foreground", "BorderBrush", "BorderThickness", "CornerRadius", "Opacity", "TextAlignment", "Stretch"
    ];
}
