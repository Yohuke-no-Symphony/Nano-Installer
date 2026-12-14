using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed record OutlineDrop(ScriptDocument Script, string Section, DesignerTarget? Target,
    IReadOnlyList<(string Section, int Order)> Changes)
{
    internal static OutlineDrop? Resolve(StudioViewModel model, StudioNode source, StudioNode anchor, OutlineDropPosition position)
    {
        var moving = source.Section;
        var destination = anchor.Section;
        if (source.IsGroup || anchor.IsGroup || moving == destination || model.Script is not { } script ||
            !model.Designer.CanMove(moving))
        {
            return null;
        }

        var group = ProjectOutline.Group(moving);
        var targetGroup = ProjectOutline.Group(destination);
        DesignerTarget? target = null;
        if (group == "Pages")
        {
            if (targetGroup != "Pages" || position == OutlineDropPosition.Inside)
            {
                return null;
            }
        }
        else if (group == "Controls")
        {
            target = ResolveControlTarget(model, script, source, anchor, position);
            if (target == null)
            {
                return null;
            }
        }
        else
        {
            return null;
        }

        var prefix = group + ".";
        var siblings = model.Nodes.Where(node => node.Section.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            (target == null || target.IsSameParent(script, node.Section))).Select(node => node.Section).ToList();
        var previousIndex = siblings.IndexOf(moving);
        siblings.Remove(moving);
        var insertAt = position == OutlineDropPosition.Inside ? siblings.Count : siblings.IndexOf(destination);
        if (insertAt < 0)
        {
            return null;
        }
        if (position == OutlineDropPosition.After)
        {
            insertAt++;
        }
        if (previousIndex == insertAt)
        {
            return null;
        }
        siblings.Insert(insertAt, moving);
        var changes = Sort(script, siblings, insertAt);
        return changes == null ? null : new(script, moving, target, changes);
    }

    private static DesignerTarget? ResolveControlTarget(StudioViewModel model, ScriptDocument script, StudioNode source,
        StudioNode anchor, OutlineDropPosition position)
    {
        var destination = anchor.Section;
        var inside = position == OutlineDropPosition.Inside;
        var current = DesignerTarget.Current(script, source.Section);
        DesignerTarget target;
        if (inside && ProjectOutline.Group(destination) == "Pages")
        {
            target = current with { Parent = "", Page = ProjectOutline.Id(destination) };
        }
        else if (inside && anchor.ControlType == "PageHost" && !DesignerHierarchy.IsLocked(script, destination))
        {
            target = current with { Parent = "", Page = model.PageId };
        }
        else if (anchor.ControlType != null)
        {
            var parent = inside ? ProjectOutline.Id(destination) : script.Get(destination, "Parent");
            target = current with { Parent = parent, Page = script.Get(destination, "Page") };
        }
        else
        {
            return null;
        }

        if (!DesignerHierarchy.Accepts(script, target, source.Section))
        {
            return null;
        }
        if (target.ContainerType(script) == "Canvas" && current.ContainerType(script) != "Canvas")
        {
            target = target with { X = 12, Y = 12 };
        }
        return target;
    }

    private static List<(string, int)>? Sort(ScriptDocument script, List<string> siblings, int index)
    {
        var previous = index == 0 ? 0 : Order(siblings[index - 1]);
        var next = index == siblings.Count - 1 ? int.MaxValue : Order(siblings[index + 1]);
        if (next - (long)previous > 1)
        {
            return [(siblings[index], previous + 1)];
        }

        var maximum = new int[siblings.Count];
        var upper = int.MaxValue;
        var nextLine = int.MaxValue;
        for (var i = siblings.Count - 1; i >= 0; i--)
        {
            var section = siblings[i];
            var line = script.Find(section)!.Line;
            if (line > nextLine)
            {
                upper--;
            }
            if (upper < 0)
            {
                return null;
            }
            if (Locked(section))
            {
                var existing = Order(section);
                if (existing > upper)
                {
                    return null;
                }
                upper = existing;
            }
            maximum[i] = upper;
            nextLine = line;
        }

        var changes = new List<(string, int)>();
        var order = 0;
        for (var i = 0; i < siblings.Count; i++)
        {
            var section = siblings[i];
            if (Locked(section))
            {
                order = maximum[i];
                continue;
            }
            order = (int)Math.Min((long)order + 1, maximum[i]);
            if (Order(section) != order || i == index && order < int.MaxValue)
            {
                changes.Add((section, order));
            }
        }
        return changes;

        int Order(string section) => int.TryParse(script.Get(section, "Order"), out var value) && value >= 0 ? value : int.MaxValue;
        bool Locked(string section) => script.Get(section, "Locked").Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    internal void Apply(ScriptDocument copy)
    {
        if (Target != null && !Target.IsSameParent(Script, Section))
        {
            DesignerHierarchy.Place(copy, Section, Target);
        }
        foreach (var (section, order) in Changes)
        {
            DesignerHierarchy.SetNumber(copy, section, "Order", order);
        }
    }
}
