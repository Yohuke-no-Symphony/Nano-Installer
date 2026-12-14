using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal static class ProjectOutline
{
    internal static readonly string[] Controls = ["Grid", "StackPanel", "Border", "Image", "Text", "Button", "RadioButton",
        "CheckBox", "TextBox", "DirectoryPicker", "ProgressBar", "ComponentList"];
    internal static readonly string[] Pages = ["Welcome", "License", "Options", "Summary", "Progress", "Finish"];
    internal static readonly string[] Groups = ["Setup", "Variables", "Files", "Directories", "Components", "Tasks", "Shortcuts",
        "Registry", "Actions", "Languages", "Theme", "Window", "Layout", "Styles", "Pages", "Controls", "Upgrade", "Uninstall", "Signing", "Output"];
    internal static readonly string[] Multiple = ["Files", "Directories", "Components", "Tasks", "Shortcuts", "Registry", "Actions", "Styles", "Pages", "Controls"];

    internal static bool UsesLayout(ScriptDocument? script) => script?.Get("Layout", "Version") == "2";

    internal static string Group(string section)
    {
        var group = section.Split('.', 2)[0];
        return Groups.FirstOrDefault(name => name.Equals(group, StringComparison.OrdinalIgnoreCase)) ?? group;
    }
    internal static string Id(string section) => section.Split('.', 2).Last();
    internal static IEnumerable<string> Items(ScriptDocument script, string group)
    {
        return script.Sections.Where(section => section.StartsWith(group + ".", StringComparison.OrdinalIgnoreCase))
            .OrderBy(section => int.TryParse(script.Get(section, "Order"), out var order) ? order : int.MaxValue);
    }

    internal static StudioNode[] Nodes(ScriptDocument script, StudioLabels labels)
    {
        var result = new List<StudioNode>();
        var useLayout = UsesLayout(script);
        var controls = Items(script, "Controls").ToArray();
        var children = controls.ToLookup(section => script.Get(section, "Parent"), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in Groups)
        {
            if (!useLayout && group is "Window" or "Layout" or "Styles")
            {
                continue;
            }
            var title = group switch
            {
                "Window" => labels.Pick("Window", "窗口", "ウィンドウ"),
                "Layout" => labels.Pick("Shared layout", "共享布局", "共有レイアウト"),
                "Styles" => labels.Pick("Styles", "样式", "スタイル"),
                _ => labels.Title(group)
            };
            if (group == "Controls" && useLayout && seen.Count == controls.Length)
            {
                continue;
            }
            result.Add(new(group, title, 0));
            if (group == "Layout")
            {
                AddNodes(children[""].Where(section => script.Get(section, "Scope") == "Shared"), 1);
            }
            if (group == "Controls")
            {
                AddNodes(controls, 1);
                continue;
            }
            foreach (var section in Items(script, group))
            {
                result.Add(new(section, Id(section), 1));
                if (group == "Pages")
                {
                    AddNodes(children[""].Where(item => script.Get(item, "Page").Equals(Id(section), StringComparison.OrdinalIgnoreCase)), 2);
                }
            }
        }
        return result.ToArray();

        void AddNodes(IEnumerable<string> roots, int depth)
        {
            var pending = new Stack<(string Item, int Depth)>(roots.Reverse().Select(root => (root, depth)));
            while (pending.TryPop(out var entry))
            {
                var item = entry.Item;
                if (!seen.Add(item))
                {
                    continue;
                }
                result.Add(new(item, Id(item), entry.Depth, script.Get(item, "Type"),
                    script.Get(item, "Locked").Equals("true", StringComparison.OrdinalIgnoreCase),
                    script.Get(item, "Visible").Equals("false", StringComparison.OrdinalIgnoreCase)));
                foreach (var child in children[Id(item)].Reverse())
                {
                    pending.Push((child, entry.Depth + 1));
                }
            }
        }
    }

    internal static string[] EditorChoices(ScriptDocument script, string section, string key)
    {
        var group = Group(section);
        var type = script.Get(section, "Type");
        if (group == "Controls" && key == "Parent")
        {
            var excluded = new HashSet<string>(DesignerHierarchy.Subtree(script, section), StringComparer.OrdinalIgnoreCase);
            return ["", .. Items(script, "Controls").Where(other => !excluded.Contains(other) &&
                DesignerHierarchy.IsContainer(script, other) && !DesignerHierarchy.IsLocked(script, other) &&
                (UsesLayout(script) || script.Get(other, "Page") == script.Get(section, "Page"))).Select(Id)];
        }
        if (UsesLayout(script) && group == "Controls")
        {
            if (key == "Source" && type == "Icon")
            {
                return ["", "Check", "Info", "Warning", "Folder", "Package"];
            }
            if (key == "Binding")
            {
                var runtime = script.GetValues("Variables").Where(pair => pair.Value.StartsWith("runtime:", StringComparison.OrdinalIgnoreCase));
                var names = runtime.Select(pair => pair.Key);
                var flags = runtime.Where(pair => pair.Value.StartsWith("runtime:bool:", StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key);
                return type switch
                {
                    "Text" => ["", "ProductName", "Version", "Publisher", "PageTitle", "PageDescription", "PageText", "Directory",
                        "Operation", "Status", "Error", .. names],
                    "Image" => ["", "Logo", "Banner"],
                    "TextBox" or "ComboBox" => ["", "Directory", .. names],
                    "DirectoryPicker" => ["", "Directory"],
                    "CheckBox" or "RadioButton" => ["", "DesktopShortcut", "StartMenuShortcut", "AllUsers", "LaunchApplication",
                        .. flags, .. Items(script, "Tasks").Select(item => "Task." + Id(item)),
                        .. Items(script, "Components").Select(item => "Component." + Id(item))],
                    "Button" => ["", .. flags],
                    _ => []
                };
            }
        }
        return Choices(script, group, key);
    }

    internal static string[] Choices(ScriptDocument script, string group, string key) => (group, key) switch
    {
        ("Pages", "Type") when UsesLayout(script) => [.. LayoutVocabulary.Pages],
        ("Pages", "Type") => Pages,
        ("Controls", "Type") when UsesLayout(script) => [.. LayoutVocabulary.Controls],
        ("Controls", "Action") when UsesLayout(script) => ["", .. LayoutVocabulary.Actions],
        ("Controls", "Style") => ["", .. Items(script, "Styles").Select(Id)],
        ("Controls", "Scope") => ["", "Page", "Shared"],
        ("Controls", "Dock") => ["", "Left", "Top", "Right", "Bottom"],
        ("Controls" or "Styles", "TextAlignment") => ["", "Left", "Center", "Right", "Justify"],
        ("Controls" or "Styles", "FontWeight") => ["", "Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold", "Black"],
        ("Controls", "Stretch") or ("Styles", "Stretch") => ["", "None", "Fill", "Uniform", "UniformToFill"],
        ("Window", "CanResize") or ("Controls", "Locked" or "Visible") => ["", "true", "false"],
        ("Layout", "Root") => [.. Items(script, "Controls").Where(item => script.Get(item, "Scope") == "Shared").Select(Id)],
        ("Layout", "StartPage") or ("Pages", "Next") or ("Controls", "Target" or "OnPage") => ["", .. Items(script, "Pages").Select(Id)],
        ("Controls", "Type") => Controls,
        ("Controls", "Action") => ["", "Next", "Back", "Cancel", "Browse", "Install", "Finish"],
        ("Styles" or "Controls", "HorizontalAlignment") => ["", "Left", "Center", "Right", "Stretch"],
        ("Styles" or "Controls", "VerticalAlignment") => ["", "Top", "Center", "Bottom", "Stretch"],
        ("Controls", "Page") => ["", .. Items(script, "Pages").Select(Id)],
        ("Controls", "Orientation") => ["", "Vertical", "Horizontal"],
        ("Actions", "Type") => ["Launch", "AddToPath"],
        ("Shortcuts", "Location") => ["Desktop", "StartMenu"],
        ("Registry", "Type") => ["String", "DWord"],
        ("Languages", "Default") => ["", "zh-CN", "en-US", "ja-JP"],
        ("Theme", "Mode") => ["", "Light", "Dark"],
        ("Upgrade", "Legacy") => ["None", "NSIS"],
        ("Setup", "Scope") => ["", "CurrentUser", "AllUsers"],
        (_, "Component") => ["", .. Items(script, "Components").Select(Id)],
        (_, "Checked" or "Selected" or "CreateShortcut" or "AllowDowngrade" or "KeepEmptyDirectories" or "DesktopShortcut" or "StartMenuShortcut" or "LaunchApplication") => ["", "true", "false"],
        ("Tasks" or "Components", "Required") => ["", "true", "false"],
        _ => []
    };

    internal static IEnumerable<string> Fields(ScriptDocument script, string section, bool includeExisting = true)
    {
        var group = Group(section);
        IEnumerable<string> allowed = ProjectCompiler.Fields(group);
        if (!UsesLayout(script))
        {
            if (group == "Controls")
            {
                allowed = allowed.Where(key => key is "Type" or "Page" or "Parent" or "Order" or "Text" or "X" or "Y" or "Width" or "Height"
                    or "Margin" or "HorizontalAlignment" or "VerticalAlignment" or "Orientation" or "Group" or "Checked" or "Action" or "Source" or "Condition" or "Binding");
            }
            if (group == "Pages")
            {
                allowed = allowed.Where(key => key is not ("Next" or "StepTitle"));
            }
        }
        if (UsesLayout(script) && group == "Controls")
        {
            var type = script.Get(section, "Type");
            var container = DesignerTarget.Current(script, section).ContainerType(script);
            allowed = allowed.Where(key => key switch
            {
                "OnPage" => script.Get(section, "Scope") == "Shared",
                "X" or "Y" => container == "Canvas",
                "Row" or "Column" or "RowSpan" or "ColumnSpan" => container == "Grid",
                "Columns" or "Rows" => type == "Grid",
                "Orientation" => type is "WrapPanel" or "StackPanel" or "ScrollViewer",
                "Dock" => container == "DockPanel",
                "Group" => type == "RadioButton",
                "Checked" => type is "CheckBox" or "RadioButton",
                "Items" => type == "ComboBox",
                "Action" => type == "Button",
                "Target" => type == "Button" && script.Get(section, "Action") == "GoTo",
                "Source" => type is "Icon" or "Image",
                "Binding" => type is "Text" or "Image" or "TextBox" or "DirectoryPicker" or "CheckBox" or "RadioButton" or "ComboBox"
                    || type == "Button" && script.Get(section, "Action") == "Toggle",
                "Text" => type is "Text" or "Button" or "TextBox" or "RadioButton" or "CheckBox",
                "Spacing" => LayoutVocabulary.Containers.Contains(type),
                "Stretch" => type == "Image",
                _ => true
            });
        }
        var keys = includeExisting ? allowed.Concat(script.GetValues(section).Keys) : allowed;
        if (group is "Window" or "Pages" or "Controls" or "Components" or "Tasks")
        {
            keys = keys.Concat(allowed.Where(key => key is "Title" or "StepTitle" or "Description" or "Text" or "Name")
                .SelectMany(key => new[] { $"{key}.zh-CN", $"{key}.en-US", $"{key}.ja-JP" }));
        }
        return keys.Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
