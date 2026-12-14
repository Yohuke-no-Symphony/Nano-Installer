using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using NanoInstaller.Dsl;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

internal sealed class DesignerPlacement(Grid host, DesignerOverlay overlay, WizardView view, StudioViewModel model)
{
    private Control[]? items;
    private Control[] Items => items ??= view.GetVisualDescendants().OfType<Control>()
        .Where(control => control.Tag is string id && model.Script?.Find("Controls." + id) != null).Reverse().ToArray();

    internal Control? Selected => model.Designer.IsElement ? Items.FirstOrDefault(control =>
        control.Tag is string id && id.Equals(ProjectOutline.Id(model.Section), StringComparison.OrdinalIgnoreCase)) : null;

    internal Rect? BoundsOf(Control item)
    {
        return item.IsEffectivelyVisible && item.TranslatePoint(default, host) is { } origin && item.Bounds.Width > 0 && item.Bounds.Height > 0
            ? new Rect(origin, item.Bounds.Size) : null;
    }

    internal Control? FindItem(Point point, Control? skip = null)
    {
        foreach (var control in Items)
        {
            if (skip == control || skip?.IsVisualAncestorOf(control) == true || BoundsOf(control) is not { } box || !box.Contains(point))
            {
                continue;
            }
            if (!control.GetVisualAncestors().TakeWhile(item => item != host).OfType<Control>()
                .Any(parent => parent.ClipToBounds && BoundsOf(parent) is { } bounds && !bounds.Contains(point)))
            {
                return control;
            }
        }
        return null;
    }

    internal DesignerTarget? Resolve(Point point, Size size, Control? moving = null, Vector offset = default)
    {
        overlay.Preview(null);
        if (model.Script is not { } script || !new Rect(host.Bounds.Size).Contains(point))
        {
            return null;
        }
        var parent = FindItem(point, moving);
        while (parent?.Tag is string parentId && !DesignerHierarchy.IsContainer(script, "Controls." + parentId) &&
            script.Get("Controls." + parentId, "Type") != "PageHost")
        {
            parent = parent.GetVisualAncestors().OfType<Control>().FirstOrDefault(candidate => candidate.Tag is string);
        }
        if (parent == null && !model.UsesLayout)
        {
            parent = view.FindControl<ContentControl>("Extension");
        }
        if (parent is null || parent.TranslatePoint(default, host) is not { } origin)
        {
            return null;
        }
        var id = parent.Tag as string ?? "";
        var section = "Controls." + id;
        var pageContent = id == "" || script.Get(section, "Type") == "PageHost";
        var target = pageContent ? new DesignerTarget("", model.PageId) : new(id, script.Get(section, "Page"));
        if (DesignerHierarchy.IsLocked(script, section))
        {
            return null;
        }
        var type = target.ContainerType(script);
        if (parent is Border { Child: Panel { Tag: null } panel } && type is "Grid" or "Canvas")
        {
            parent = panel;
            origin = panel.TranslatePoint(default, host) ?? origin;
        }
        var local = point - origin;
        var siblings = Items.Where(item => item != moving && item.Tag is string key && target.IsSameParent(script, "Controls." + key))
            .Select(item => (Id: "Controls." + item.Tag, Box: BoundsOf(item))).Where(item => item.Box.HasValue)
            .Select(item => (item.Id, Box: item.Box!.Value)).ToArray();
        if (type == "Canvas")
        {
            var x = point.X - offset.X;
            var y = point.Y - offset.Y;
            var area = new Rect(origin, parent.Bounds.Size);
            var boxes = siblings.Select(sibling => sibling.Box).Append(area);
            var vertical = Snap(ref x, size.Width, boxes.SelectMany(box => new[] { box.Left, box.Center.X, box.Right }));
            var horizontal = Snap(ref y, size.Height, boxes.SelectMany(box => new[] { box.Top, box.Center.Y, box.Bottom }));
            x = Math.Clamp(x - origin.X, 0, Math.Max(0, area.Width - size.Width));
            y = Math.Max(0, y - origin.Y);
            if (model.UsesLayout)
            {
                y = Math.Min(y, Math.Max(0, area.Height - size.Height));
            }
            overlay.Preview(new Rect(origin.X + x, origin.Y + y, size.Width, size.Height), vertical, horizontal);
            return target with { X = (int)Math.Round(x), Y = (int)Math.Round(y) };
        }
        if (type == "Grid" && parent is Grid grid && model.UsesLayout)
        {
            var column = Track(local.X, grid.ColumnDefinitions.Select(item => item.ActualWidth), grid.ColumnSpacing, grid.Bounds.Width);
            var row = Track(local.Y, grid.RowDefinitions.Select(item => item.ActualHeight), grid.RowSpacing, grid.Bounds.Height);
            overlay.Preview(new Rect(origin.X + column.Start, origin.Y + row.Start, column.Length, row.Length));
            return target with { Column = column.Index, Row = row.Index };
        }
        var across = type == "WrapPanel" ? script.Get(section, "Orientation") != "Vertical" :
            script.Get(section, "Orientation") == "Horizontal";
        var ordered = siblings.OrderBy(item => across ? item.Box.Center.X : item.Box.Center.Y).ToArray();
        var next = ordered.FirstOrDefault(item => across ? item.Box.Center.X > point.X : item.Box.Center.Y > point.Y);
        var edge = next.Id != null ? next.Box.TopLeft : ordered.Length == 0 ? origin :
            across ? ordered[^1].Box.TopRight : ordered[^1].Box.BottomLeft;
        overlay.Preview(across ? new(edge.X, origin.Y, 3, parent.Bounds.Height) : new(origin.X, edge.Y, parent.Bounds.Width, 3));
        return target with { Before = next.Id ?? "" };
    }

    private double? Snap(ref double origin, double dimension, IEnumerable<double> positions)
    {
        double? marker = null;
        var tolerance = 4 / model.Zoom;
        var shift = 0d;
        foreach (var position in positions)
        {
            for (var i = 0; i < 3; i++)
            {
                var delta = position - origin - dimension * i / 2;
                if (Math.Abs(delta) < tolerance)
                {
                    tolerance = Math.Abs(delta);
                    shift = delta;
                    marker = position;
                }
            }
        }
        origin += shift;
        return marker;
    }

    private static (int Index, double Start, double Length) Track(double coordinate, IEnumerable<double> tracks, double spacing, double fallback)
    {
        var index = 0;
        var start = 0d;
        (int Index, double Start, double Length) result = (0, 0, fallback);
        foreach (var length in tracks)
        {
            result = (index++, start, length);
            if (coordinate < start + length + spacing / 2)
            {
                break;
            }
            start += length + spacing;
        }
        return result;
    }
}
