using System.Globalization;
using System.Text;
using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed class LegacyLayoutConverter
{
    private static readonly string[] stages = ["Welcome", "Options", "Summary", "Progress", "Finish"];
    private readonly ScriptDocument source;
    private readonly InstallPlan original;
    private readonly InstallPlan template;
    private readonly HashSet<string> controls;
    private readonly HashSet<string> pages;
    private readonly HashSet<string> retired = new(StringComparer.OrdinalIgnoreCase);
    private readonly StringBuilder layout = new();
    private readonly string newline;
    private string? scopeBinding;

    private LegacyLayoutConverter(ScriptDocument source)
    {
        this.source = source;
        original = ProjectCompiler.CompileText(source.ToString(), AppContext.BaseDirectory, scanFiles: false).Plan;
        var path = Path.Combine(AppContext.BaseDirectory, "templates", "LegacyLayout.nsiw");
        template = ProjectCompiler.Compile(path, scanFiles: false).Plan;
        controls = original.Controls.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        pages = original.Pages.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        newline = source.Lines.FirstOrDefault(line => line.Ending.Length > 0)?.Ending ?? Environment.NewLine;
    }

    /// <summary>Expands v1 implicit pages and extension areas into an editable, validated v2 layout.</summary>
    public static string Convert(string source)
    {
        var document = ScriptDocument.Parse(source);
        return document.Find("Layout") is not null ? source : new LegacyLayoutConverter(document).Build();
    }

    private string Build()
    {
        var sequence = MaterializePages();
        AddSection("Window", template.Window);
        var shared = template.Controls.Where(item => item.Get("Scope") == "Shared").ToArray();
        var ids = Reserve(shared);
        AddSection("Layout", new(StringComparer.OrdinalIgnoreCase)
        {
            ["Version"] = LayoutVocabulary.VERSION.ToString(CultureInfo.InvariantCulture),
            ["StartPage"] = sequence[0].Id,
            ["Root"] = ids[template.Layout["Root"]]
        });
        foreach (var style in template.Styles)
        {
            if (style.Id == "Primary" && source.Find("Theme", "Accent") is { Value: { } accent })
            {
                style.Values["Background"] = accent;
            }
            AddSection("Styles." + style.Id, style.Values);
        }
        CopyControls(shared, ids, null);
        foreach (var page in sequence)
        {
            BuildPage(page);
        }

        var result = new StringBuilder();
        foreach (var line in source.Lines)
        {
            if (line.Key is not null && retired.Contains(line.Section + "/" + line.Key))
            {
                result.Append("; ");
            }
            result.Append(line.Text).Append(line.Ending);
        }
        if (result.Length > 0 && result[^1] != '\n')
        {
            result.Append(newline);
        }
        var converted = result.Append(layout).ToString();
        ProjectCompiler.CompileText(converted, AppContext.BaseDirectory, scanFiles: false);
        return converted;
    }

    private List<PlanItem> MaterializePages()
    {
        var sequence = original.Pages.OrderBy(Order).ToList();
        foreach (var type in stages)
        {
            if (sequence.Any(page => page.Get("Type") == type))
            {
                continue;
            }
            var index = sequence.FindIndex(page =>
                Array.IndexOf(stages, page.Get("Type")) > Array.IndexOf(stages, type));
            sequence.Insert(index < 0 ? sequence.Count : index, NewPage(type));
        }

        var terminal = new List<PlanItem>();
        foreach (var type in new[] { "Summary", "Progress", "Finish" })
        {
            var first = sequence.First(page => page.Get("Type") == type);
            sequence.Remove(first);
            terminal.Add(first);
            retired.Add("Pages." + first.Id + "/Condition");
            foreach (var duplicate in sequence.Where(page => page.Get("Type") == type))
            {
                duplicate.Values["Type"] = "Custom";
                source.Set("Pages." + duplicate.Id, "Type", "Custom");
            }
        }
        if (sequence[0].Get("Condition").Length > 0)
        {
            sequence.Insert(0, NewPage("Welcome"));
        }
        sequence.AddRange(terminal);
        var stable = sequence.All(page => page.Values.ContainsKey("Order"))
            && sequence.Zip(sequence.Skip(1), (left, right) => Order(left) < Order(right)).All(increasing => increasing);
        if (!stable)
        {
            for (var index = 0; index < sequence.Count; index++)
            {
                source.Set("Pages." + sequence[index].Id, "Order", ((index + 1) * 10).ToString(CultureInfo.InvariantCulture));
            }
        }
        return sequence;
    }

    private PlanItem NewPage(string type)
    {
        var id = Unique(pages, type);
        source.Set("Pages." + id, "Type", type);
        return new(id, new() { ["Type"] = type });
    }

    private void BuildPage(PlanItem page)
    {
        var type = page.Get("Type");
        var prototype = type is "License" or "Custom" ? "Welcome" : type;
        var members = template.Controls.Where(item => item.Get("Page") == prototype
            && (prototype == type || item.Get("Type") is "Grid" or "StackPanel" or "ScrollViewer" or "Button")).ToArray();
        var ids = Reserve(members);
        CopyControls(members, ids, page.Id);
        var area = ids[prototype + "Area"];
        if (!members.Any(item => item.Get("Binding") == "PageTitle"))
        {
            AddControl(page.Id, area, "Text", "Heading", ("Binding", "PageTitle"), ("Style", "Heading"), ("Order", "1"));
        }
        if (LocalizedField(page, "Description"))
        {
            AddControl(page.Id, area, "Text", "Details", ("Binding", "PageDescription"), ("Style", "Muted"), ("Order", "2"));
        }
        if (type == "License")
        {
            AddControl(page.Id, area, "LicenseViewer", "Agreement", ("Order", "3"));
        }
        else if (LocalizedField(page, "Text"))
        {
            AddControl(page.Id, area, "Text", "Message", ("Binding", "PageText"), ("Order", "3"));
        }
        if (type == "Welcome" && original.Theme.ContainsKey("Banner"))
        {
            AddControl(page.Id, area, "Image", "Banner", ("Binding", "Banner"), ("Height", "112"), ("Order", "4"));
        }
        ConvertControls(page, area);
    }

    private void ConvertControls(PlanItem page, string area)
    {
        var items = original.Controls.Where(control =>
            control.Get("Page").Equals(page.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (items.Length == 0)
        {
            return;
        }

        var children = items.OrderBy(Order).ToLookup(item => item.Get("Parent"), StringComparer.OrdinalIgnoreCase);
        var height = children[""].Max(item => int.Parse(item.Get("Y", "0"), CultureInfo.InvariantCulture)
            + int.Parse(item.Get("Height", "48"), CultureInfo.InvariantCulture));
        var canvas = AddControl(page.Id, area, "Canvas", "Extension",
            ("MinHeight", Math.Clamp(height, 1, 65534).ToString(CultureInfo.InvariantCulture)));
        foreach (var item in items)
        {
            var section = "Controls." + item.Id;
            if (item.Get("Parent").Length == 0)
            {
                source.Set(section, "Parent", canvas);
            }
            switch (item.Get("Type"))
            {
                case "Grid":
                    var rows = children[item.Id].ToArray();
                    source.Set(section, "Spacing", "6");
                    if (rows.Length > 0)
                    {
                        source.Set(section, "Rows", string.Join(',', Enumerable.Repeat("Auto", rows.Length)));
                        for (var i = 0; i < rows.Length; i++)
                        {
                            source.Set("Controls." + rows[i].Id, "Row", i.ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    break;
                case "StackPanel":
                    source.Set(section, "Spacing", "6");
                    break;
                case "Border":
                    source.Set(section, "CornerRadius", "8");
                    source.Set(section, "Padding", "8");
                    source.Set(section, "Spacing", "6");
                    source.Set(section, "Background", original.Theme.GetValueOrDefault("Mode") == "Dark" ? "#262933" : "#F2F5FB");
                    break;
                case "Button":
                    if (item.Get("Action") is not ("Back" or "Browse" or "Cancel"))
                    {
                        var action = page.Get("Type") switch
                        {
                            "Summary" => "Install",
                            "Progress" => "Retry",
                            "Finish" => "Finish",
                            _ => "Next"
                        };
                        if (item.Get("Action") != action)
                        {
                            source.Set(section, "Action", action);
                        }
                    }
                    break;
            }
            if (item.Get("Type") != "Button")
            {
                retired.Add(section + "/Action");
            }
            if (item.Get("Type") == "Text")
            {
                ConvertTextBinding(section, item.Get("Binding"));
            }
            else if (!HasCompatibleBinding(item))
            {
                retired.Add(section + "/Binding");
            }
        }
    }

    private void ConvertTextBinding(string section, string binding)
    {
        if (binding is "DesktopShortcut" or "StartMenuShortcut")
        {
            source.Set(section, "Binding", "Task." + binding);
        }
        else if (binding == "AllUsers")
        {
            if (scopeBinding == null)
            {
                var name = Unique(original.Computed.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), "AllUsers");
                source.Set("Computed", name, "Scope == 'AllUsers'");
                scopeBinding = "Computed." + name;
            }
            source.Set(section, "Binding", scopeBinding);
        }
    }

    private bool HasCompatibleBinding(PlanItem item)
    {
        var key = item.Get("Binding");
        return item.Get("Type") switch
        {
            "TextBox" => key == "Directory" || original.VariableTypes.ContainsKey(key),
            "CheckBox" or "RadioButton" => key is "AllUsers" or "DesktopShortcut" or "StartMenuShortcut" or "LaunchApplication"
                || key.StartsWith("Task.", StringComparison.Ordinal) || key.StartsWith("Component.", StringComparison.Ordinal)
                || original.VariableTypes.GetValueOrDefault(key) == "bool",
            "DirectoryPicker" => key == "Directory",
            _ => false
        };
    }

    private Dictionary<string, string> Reserve(IEnumerable<PlanItem> items)
    {
        return items.ToDictionary(item => item.Id, item => Unique(controls, item.Id), StringComparer.OrdinalIgnoreCase);
    }

    private void CopyControls(IEnumerable<PlanItem> items, Dictionary<string, string> ids, string? page)
    {
        foreach (var item in items)
        {
            var fields = new Dictionary<string, string>(item.Values, StringComparer.OrdinalIgnoreCase);
            if (page is not null)
            {
                fields["Page"] = page;
            }
            if (fields.TryGetValue("Parent", out var parent))
            {
                fields["Parent"] = ids[parent];
            }
            AddSection("Controls." + ids[item.Id], fields);
        }
    }

    private string AddControl(string page, string parent, string type, string suffix, params (string Key, string Value)[] props)
    {
        var id = Unique(controls, page + suffix);
        var fields = new Dictionary<string, string> { ["Type"] = type, ["Page"] = page, ["Parent"] = parent };
        foreach (var (key, value) in props)
        {
            fields[key] = value;
        }
        AddSection("Controls." + id, fields);
        return id;
    }

    private void AddSection(string name, Dictionary<string, string> fields)
    {
        layout.Append(newline).Append('[').Append(name).Append(']').Append(newline);
        foreach (var field in fields)
        {
            layout.Append(field.Key).Append('=').Append(ScriptDocument.Encode(field.Value)).Append(newline);
        }
    }

    private static bool LocalizedField(PlanItem page, string key)
    {
        return page.Values.Keys.Any(value => value.Equals(key, StringComparison.OrdinalIgnoreCase)
            || value.StartsWith(key + ".", StringComparison.OrdinalIgnoreCase));
    }

    private static int Order(PlanItem item) => int.TryParse(item.Get("Order"), out var order) ? order : int.MaxValue;

    private static string Unique(HashSet<string> reserved, string preferred)
    {
        var result = preferred;
        for (var index = 2; !reserved.Add(result); index++)
        {
            result = preferred + index.ToString(CultureInfo.InvariantCulture);
        }
        return result;
    }
}
