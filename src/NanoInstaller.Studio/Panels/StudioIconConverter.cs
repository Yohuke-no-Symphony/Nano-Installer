using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Material.Icons;

namespace NanoInstaller.Studio;

/// <summary>Shares the same vector glyphs across the toolbox and project tree.</summary>
public sealed class StudioIconConverter : IValueConverter
{
    private static readonly Dictionary<string, Geometry> glyphs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Grid"] = StreamGeometry.Parse("M2 2H22V22H2Z M4 4V11H11V4Z M13 4V11H20V4Z M4 13V20H11V13Z M13 13V20H20V13Z"),
        ["StackPanel"] = StreamGeometry.Parse("M2 2H22V7H2Z M2 10H22V14H2Z M2 17H22V22H2Z"),
        ["Border"] = StreamGeometry.Parse("M6 2H18Q22 2 22 6V18Q22 22 18 22H6Q2 22 2 18V6Q2 2 6 2Z M6 4Q4 4 4 6V18Q4 20 6 20H18Q20 20 20 18V6Q20 4 18 4Z"),
        ["Image"] = StreamGeometry.Parse("M2 3H22V21H2Z M4 5V18L9 12L12 15L16 10L20 16V5Z M6 9A2 2 0 1 1 10 9A2 2 0 1 1 6 9Z"),
        ["Text"] = StreamGeometry.Parse("M3 3H21V8H19V5H13.3V19H16V21H8V19H10.7V5H5V8H3Z"),
        ["Button"] = StreamGeometry.Parse("M5 5H19Q23 5 23 9V15Q23 19 19 19H5Q1 19 1 15V9Q1 5 5 5Z M5 7Q3 7 3 9V15Q3 17 5 17H19Q21 17 21 15V9Q21 7 19 7Z M7 11H17V13H7Z"),
        ["RadioButton"] = StreamGeometry.Parse("M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12Z M4 12A8 8 0 1 0 20 12A8 8 0 1 0 4 12Z M7 12A5 5 0 1 1 17 12A5 5 0 1 1 7 12Z"),
        ["CheckBox"] = StreamGeometry.Parse("M2 2H22V22H2Z M4 4V20H20V4Z M6 12L7.5 10.5L11 14L17 7.5L18.5 9L11 17Z"),
        ["TextBox"] = StreamGeometry.Parse("M1 5H23V19H1Z M3 7V17H21V7Z M6 8H12V10H10V14H12V16H6V14H8V10H6Z M14 13H19V15H14Z"),
        ["DirectoryPicker"] = StreamGeometry.Parse("M1 4H10L12 6H21V10H24L20 21H1Z M3 6V15L5 10H19V8H11L9 6Z M6.5 12L4 19H18.5L21 12Z"),
        ["ProgressBar"] = StreamGeometry.Parse("M1 6H23V18H1Z M3 8V16H21V8Z M4.5 9.5H14V14.5H4.5Z"),
        ["ComponentList"] = StreamGeometry.Parse("M2 2H7V7H2Z M10 3H22V6H10Z M2 10H7V15H2Z M10 11H22V14H10Z M2 18H7V23H2Z M10 19H22V22H10Z"),
        ["Canvas"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.CursorMove)),
        ["WrapPanel"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.ViewGridOutline)),
        ["DockPanel"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.DockLeft)),
        ["ScrollViewer"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.ArrowSplitVertical)),
        ["PageHost"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.PageLayoutBody)),
        ["Icon"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.VectorSquare)),
        ["Separator"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.TextShort)),
        ["Spacer"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.ArrowExpandHorizontal)),
        ["ComboBox"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.FormDropdown)),
        ["ScopeSelector"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.AccountMultiple)),
        ["TaskList"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.CheckboxMultipleMarkedOutline)),
        ["ShortcutOptions"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.OpenInNew)),
        ["StepList"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.FormatListNumbered)),
        ["LanguageSelector"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.Translate)),
        ["StatusText"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.MessageTextOutline)),
        ["ErrorText"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.AlertCircleOutline)),
        ["Summary"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.ClipboardCheckOutline)),
        ["LicenseViewer"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.FileDocumentOutline)),
        ["DiskSpace"] = StreamGeometry.Parse(MaterialIconDataProvider.GetData(MaterialIconKind.Harddisk)),
        ["Group"] = StreamGeometry.Parse("M1 4H10L12 6H23V21H1Z M3 6V9H21V8H11L9 6Z M3 11V19H21V11Z"),
        ["Item"] = StreamGeometry.Parse("M4 1H14L20 7V23H4Z M6 3V21H18V9H12V3Z M8 12H16V14H8Z M8 16H15V18H8Z")
    };

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            StudioNode node => node.ControlType ?? (node.IsGroup ? "Group" : "Item"),
            string type => type,
            _ => "Item"
        };
        return glyphs.GetValueOrDefault(key, glyphs["Item"]);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
