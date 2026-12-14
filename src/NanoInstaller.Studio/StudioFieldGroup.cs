using CommunityToolkit.Mvvm.ComponentModel;

namespace NanoInstaller.Studio;

internal sealed partial class StudioFieldGroup : ObservableObject
{
    private readonly Action<bool>? remember;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibleFields))]
    private bool isExpanded;

    private StudioFieldGroup(StudioField[] fields, string? header = null, bool expanded = true, Action<bool>? remember = null)
    {
        Fields = fields;
        Header = header;
        isExpanded = expanded;
        this.remember = remember;
    }

    public string? Header { get; }
    public bool HasHeader => Header != null;
    public StudioField[] Fields { get; }
    public StudioField[] VisibleFields => IsExpanded ? Fields : [];

    partial void OnIsExpandedChanged(bool value) => remember?.Invoke(value);

    internal static StudioFieldGroup[] Create(string group, StudioField[] fields, StudioLabels labels,
        Dictionary<(string Group, StudioFieldCategory Category), bool> expansion)
    {
        if (fields.Length == 0)
        {
            return [];
        }
        if (group is not ("Window" or "Layout" or "Styles" or "Pages" or "Controls"))
        {
            return [new(fields)];
        }

        var groups = fields.GroupBy(field => Category(field.Key)).OrderBy(items => items.Key);
        return [.. groups.Select(items =>
        {
            var key = (group, items.Key);
            var expanded = items.Key is StudioFieldCategory.General or StudioFieldCategory.EntryPoints
                or StudioFieldCategory.Content or StudioFieldCategory.Geometry;
            return new StudioFieldGroup([.. items], labels.FieldHeader(group, items.Key),
                expansion.GetValueOrDefault(key, expanded), value => expansion[key] = value);
        })];
    }

    private static StudioFieldCategory Category(string key) => key.ToUpperInvariant() switch
    {
        "TYPE" or "PAGE" or "PARENT" or "ORDER" or "SCOPE" or "ONPAGE" or "VERSION"
            => StudioFieldCategory.General,
        "ROOT" or "STARTPAGE" => StudioFieldCategory.EntryPoints,
        "TITLE" or "STEPTITLE" or "DESCRIPTION" or "TEXT" or "BINDING" or "SOURCE" or "ITEMS" or "ICON"
            => StudioFieldCategory.Content,
        "X" or "Y" or "WIDTH" or "HEIGHT" or "MINWIDTH" or "MINHEIGHT" or "MAXWIDTH" or "MAXHEIGHT" or "CANRESIZE"
            => StudioFieldCategory.Geometry,
        "HORIZONTALALIGNMENT" or "VERTICALALIGNMENT" or "MARGIN" or "PADDING" or "SPACING" or "ORIENTATION" or "DOCK"
            or "COLUMNS" or "ROWS" or "ROW" or "COLUMN" or "ROWSPAN" or "COLUMNSPAN" or "STRETCH"
            => StudioFieldCategory.Arrangement,
        "STYLE" or "FOREGROUND" or "BACKGROUND" or "BORDERBRUSH" or "BORDERTHICKNESS" or "CORNERRADIUS" or "OPACITY"
            => StudioFieldCategory.Appearance,
        "FONTFAMILY" or "FONTSIZE" or "FONTWEIGHT" or "TEXTALIGNMENT" => StudioFieldCategory.Typography,
        "ACTION" or "TARGET" or "NEXT" or "CONDITION" or "STATE" or "VISIBLE" or "LOCKED" or "CHECKED" or "GROUP"
            => StudioFieldCategory.Behavior,
        var name when name.EndsWith(".ZH-CN", StringComparison.Ordinal) || name.EndsWith(".EN-US", StringComparison.Ordinal)
            || name.EndsWith(".JA-JP", StringComparison.Ordinal) => StudioFieldCategory.Localization,
        _ => StudioFieldCategory.Other
    };
}
