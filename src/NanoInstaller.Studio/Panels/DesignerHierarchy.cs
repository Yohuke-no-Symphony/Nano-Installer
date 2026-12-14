using System.Globalization;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal static class DesignerHierarchy
{
    private const int MAX_LAYOUT_DEPTH = 128;

    internal static bool IsContainer(ScriptDocument script, string section)
    {
        var type = script.Get(section, "Type");
        return ProjectOutline.UsesLayout(script) ? LayoutVocabulary.Containers.Contains(type) : type is "Grid" or "StackPanel" or "Border";
    }

    internal static bool IsLocked(ScriptDocument script, string section)
    {
        if (ProjectOutline.Group(section) != "Controls")
        {
            return false;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (seen.Add(section))
        {
            if (script.Get(section, "Locked").Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (script.Get(section, "Parent") is not { Length: > 0 } parent)
            {
                return false;
            }
            section = "Controls." + parent;
        }
        return true;
    }

    internal static bool IsRoot(ScriptDocument script, string section) =>
        ProjectOutline.Group(section) == "Controls" &&
        script.Get("Layout", "Root").Equals(ProjectOutline.Id(section), StringComparison.OrdinalIgnoreCase);

    internal static string PageFor(ScriptDocument script, string section, string currentPage)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string>? allowed = null;
        while (seen.Add(section))
        {
            if (script.Get(section, "Page") is { Length: > 0 } page)
            {
                return page;
            }
            if (script.Get(section, "OnPage") is { Length: > 0 } filter)
            {
                var ids = LayoutPageFilter.Parse(filter);
                if (allowed == null)
                {
                    allowed = new(ids, StringComparer.OrdinalIgnoreCase);
                }
                else
                {
                    allowed.IntersectWith(ids);
                }
            }
            if (script.Get(section, "Parent") is not { Length: > 0 } parent)
            {
                break;
            }
            section = "Controls." + parent;
        }
        if (allowed == null || allowed.Contains(currentPage))
        {
            return currentPage;
        }
        return ProjectOutline.Items(script, "Pages").Select(ProjectOutline.Id).FirstOrDefault(allowed.Contains) ?? currentPage;
    }

    internal static string? RewritePageFilter(ScriptDocument script, string section, string original, string? replacement = null)
    {
        if (script.Get(section, "OnPage") is not { Length: > 0 } filter || script.Get(section, "Scope") != "Shared" ||
            ProjectOutline.Group(section) != "Controls")
        {
            return null;
        }
        var ids = LayoutPageFilter.Parse(filter);
        if (!ids.Contains(original, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }
        return string.Join(',', ids.Select(id => id.Equals(original, StringComparison.OrdinalIgnoreCase) ? replacement : id)
            .Where(id => id != null));
    }

    internal static List<string> Subtree(ScriptDocument script, string section) => Subtree(script, section, out _);

    private static List<string> Subtree(ScriptDocument script, string section, out int height)
    {
        height = 1;
        var result = new List<string> { section };
        if (ProjectOutline.Group(section) is not ("Controls" or "Pages"))
        {
            return result;
        }
        var controls = ProjectOutline.Items(script, "Controls").ToArray();
        var children = controls.ToLookup(child =>
            script.Get(child, "Parent") is { Length: > 0 } parent ? "Controls." + parent : "Pages." + script.Get(child, "Page"),
            StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { section };
        if (ProjectOutline.Group(section) == "Pages")
        {
            var id = ProjectOutline.Id(section);
            result.AddRange(controls.Where(item => RewritePageFilter(script, item, id) == "" && visited.Add(item)));
        }
        var endOfLevel = result.Count;
        for (var index = 0; index < result.Count; index++)
        {
            result.AddRange(children[result[index]].Where(visited.Add));
            if (index + 1 == endOfLevel && endOfLevel < result.Count)
            {
                height++;
                endOfLevel = result.Count;
            }
        }
        return result;
    }

    internal static bool Accepts(ScriptDocument script, DesignerTarget target, string? moving = null)
    {
        var layout = ProjectOutline.UsesLayout(script);
        if (target.Page.Length > 0 && script.Find("Pages." + target.Page) is null)
        {
            return false;
        }
        var subtreeHeight = 1;
        if (moving != null && !target.IsSameParent(script, moving))
        {
            var subtree = IsContainer(script, moving) ? Subtree(script, moving, out subtreeHeight) : [moving];
            if (subtree.Any(section => script.Get(section, "Locked").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                target.Page.Length > 0 && script.Get(section, "Type") == "PageHost"))
            {
                return false;
            }
        }
        if (target.Parent.Length == 0)
        {
            return target.Page.Length > 0 && (!layout || subtreeHeight <= MAX_LAYOUT_DEPTH);
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var id = target.Parent;
        while (seen.Add(id))
        {
            var parent = "Controls." + id;
            if (parent.Equals(moving, StringComparison.OrdinalIgnoreCase) || !IsContainer(script, parent) ||
                script.Get(parent, "Locked").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                !script.Get(parent, "Page").Equals(target.Page, StringComparison.OrdinalIgnoreCase) ||
                layout && (seen.Count + subtreeHeight > MAX_LAYOUT_DEPTH || (script.Get(parent, "Scope") == "Shared") != (target.Page.Length == 0)))
            {
                return false;
            }
            id = script.Get(parent, "Parent");
            if (id.Length == 0)
            {
                return target.Page.Length > 0 || layout && IsRoot(script, parent);
            }
        }
        return false;
    }

    internal static void AssignScope(ScriptDocument script, string section, string page)
    {
        if (page.Length == 0)
        {
            script.Remove(section, "Page");
            script.Set(section, "Scope", "Shared");
        }
        else
        {
            script.Remove(section, "Scope");
            script.Remove(section, "OnPage");
            script.Set(section, "Page", page);
        }
    }

    internal static void Place(ScriptDocument script, string section, DesignerTarget target)
    {
        target.ApplyAlignment(script, section);
        var sameParent = target.IsSameParent(script, section);
        var type = target.ContainerType(script);
        if (!sameParent)
        {
            var subtree = Subtree(script, section);
            if (target.Parent.Length == 0)
            {
                script.Remove(section, "Parent");
            }
            else
            {
                script.Set(section, "Parent", target.Parent);
            }
            foreach (var child in subtree)
            {
                AssignScope(script, child, target.Page);
            }
            foreach (var key in new[] { "RowSpan", "ColumnSpan", "Dock", "Order" })
            {
                script.Remove(section, key);
            }
        }
        foreach (var key in new[] { "X", "Y", "Row", "Column" })
        {
            var applicable = key is "X" or "Y" ? type == "Canvas" : type == "Grid" && ProjectOutline.UsesLayout(script);
            if (!applicable)
            {
                script.Remove(section, key);
            }
        }
        if (type == "Canvas")
        {
            SetNumber(script, section, "X", target.X);
            SetNumber(script, section, "Y", target.Y);
        }
        else if (type == "Grid" && ProjectOutline.UsesLayout(script))
        {
            SetNumber(script, section, "Column", target.Column);
            SetNumber(script, section, "Row", target.Row);
        }
        else if (target.Before != null)
        {
            var siblings = ProjectOutline.Items(script, "Controls").Where(other =>
                !other.Equals(section, StringComparison.OrdinalIgnoreCase) && target.IsSameParent(script, other)).ToList();
            var index = siblings.FindIndex(other => other.Equals(target.Before, StringComparison.OrdinalIgnoreCase));
            siblings.Insert(index < 0 ? siblings.Count : index, section);
            for (var i = 0; i < siblings.Count; i++)
            {
                SetNumber(script, siblings[i], "Order", i + 1);
            }
        }
    }

    internal static void SetNumber(ScriptDocument script, string section, string key, int value)
    {
        script.Set(section, key, Math.Max(0, value).ToString(CultureInfo.InvariantCulture));
    }

    private static string RenameHeader(string text, string from, string to)
    {
        var index = text.IndexOf(from, StringComparison.OrdinalIgnoreCase);
        return text[..index] + to + text[(index + from.Length)..];
    }

    internal static string Rename(ScriptDocument script, string section, string id)
    {
        var group = ProjectOutline.Group(section);
        var original = ProjectOutline.Id(section);
        var replacement = group + "." + id;
        var source = string.Concat(script.Lines.Select(line =>
            line.IsHeader && line.Section.Equals(section, StringComparison.OrdinalIgnoreCase)
                ? RenameHeader(line.Text, line.Section, replacement) + line.Ending
                : line.Text + line.Ending));
        var result = ScriptDocument.Parse(source);
        foreach (var other in result.Sections)
        {
            var reference = (group, ProjectOutline.Group(other)) switch
            {
                ("Controls", "Layout") => "Root",
                ("Controls", "Controls") => "Parent",
                ("Pages", "Layout") => "StartPage",
                ("Pages", "Pages") => "Next",
                ("Pages", "Controls") => "Page",
                ("Styles", "Controls") => "Style",
                _ => null
            };
            if (reference != null && result.Get(other, reference).Equals(original, StringComparison.OrdinalIgnoreCase))
            {
                result.Set(other, reference, id);
            }
            if (group == "Pages" && RewritePageFilter(result, other, original, id) is { } updated)
            {
                result.Set(other, "OnPage", updated);
            }
            if (group == "Pages" && result.Get(other, "Action") == "GoTo" &&
                result.Get(other, "Target").Equals(original, StringComparison.OrdinalIgnoreCase))
            {
                result.Set(other, "Target", id);
            }
        }
        return result.ToString();
    }
}
