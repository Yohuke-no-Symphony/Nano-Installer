namespace NanoInstaller.Studio;

internal sealed partial record StudioLabels
{
    internal string FieldName(string group, string key)
    {
        if (ProjectOutline.HasCustomKeys(group))
        {
            return key;
        }
        var segments = key.Split('.', 2);
        var name = Get($"Fields.{group}.{segments[0]}", Get("Fields." + segments[0], segments[0]));
        return segments.Length == 1 ? name : $"{name} ({Get("Locale." + segments[1], segments[1])})";
    }

    internal string ChoiceName(string group, string key, string value)
    {
        if (value.Length == 0 || key == "Root" && group == "Layout" || key is "Parent" or "Page" or "OnPage" or "StartPage"
            or "Next" or "Style" or "Target" or "Component")
        {
            return value;
        }
        var prefix = (group, key) switch
        {
            ("Controls", "Type") => "Controls",
            ("Pages", "Type") => "Pages",
            ("Controls", "Binding") => "Binding",
            ("Controls", "Action") => "Action",
            ("Controls", "Source") => "Icon",
            ("Languages", "Default") => "Locale",
            (_, "FontWeight") => "Weight",
            _ => "Choice"
        };
        return Get(prefix + "." + value, value);
    }

    internal string SectionName(string section)
    {
        var group = ProjectOutline.Group(section);
        var title = Title(group);
        return section.Contains('.') ? $"{title} · {ProjectOutline.Id(section)}" : title;
    }
}
