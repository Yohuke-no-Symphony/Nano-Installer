using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using NanoInstaller.Dsl;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

internal sealed class DesignerPlacement(Grid host, DesignerOverlay overlay, WizardView view, StudioViewModel model)
{
    private Control[]? items;
    private Control? lastParent;
    private Control? lastMoving;
    private Rect lastArea;
    private (string Id, Rect Box)[] siblings = [];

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

    internal DesignerTarget? Resolve(Point point, string controlType, DesignerSnapOptions options, Control? moving = null, Vector offset = default)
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
        if (parent is Border { Child: Control { Tag: null } inner })
        {
            parent = inner;
            origin = inner.TranslatePoint(default, host) ?? origin;
        }
        var area = new Rect(origin, parent.Bounds.Size);
        if (parent is Border frame)
        {
            area = area.Deflate(frame.BorderThickness).Deflate(frame.Padding);
            origin = area.Position;
        }
        var local = point - origin;
        var margin = moving?.Margin ?? default;
        if (!PrepareTarget(script, parent, area, moving, target))
        {
            return null;
        }
        var size = moving?.Bounds.Size ?? DesignerControlDefaults.FixedSize(controlType, type, model.UsesLayout);
        var desired = new Rect(point - offset, size ?? area.Size);
        if (type == "Canvas")
        {
            var resolver = new DesignerSnapResolver(area, siblings, model.Zoom, options);
            var snap = resolver.Move(desired, margin, !model.UsesLayout);
            overlay.Preview(snap.Bounds, snap.Vertical, snap.Horizontal, options.Grid ? area : null);
            return target with
            {
                X = (int)Math.Round(snap.Bounds.X - origin.X - margin.Left),
                Y = (int)Math.Round(snap.Bounds.Y - origin.Y - margin.Top)
            };
        }
        if (type == "Grid" && parent is Grid grid && model.UsesLayout)
        {
            var sameParent = moving?.GetVisualParent() == grid;
            var column = Track(local.X, grid.ColumnDefinitions.Select(item => item.ActualWidth), grid.ColumnSpacing,
                grid.Bounds.Width, sameParent ? Grid.GetColumnSpan(moving!) : 1);
            var row = Track(local.Y, grid.RowDefinitions.Select(item => item.ActualHeight), grid.RowSpacing,
                grid.Bounds.Height, sameParent ? Grid.GetRowSpan(moving!) : 1);
            var cell = new Rect(origin.X + column.Start, origin.Y + row.Start, column.Length, row.Length);
            var resolver = new DesignerSnapResolver(cell, siblings, model.Zoom, options);
            var aligned = resolver.Align(target with { Column = column.Index, Row = row.Index }, desired, margin, size.HasValue, size.HasValue);
            overlay.Preview(cell, aligned.Vertical, aligned.Horizontal, options.Grid ? cell : null);
            return aligned.Target;
        }
        var across = parent switch
        {
            WrapPanel wrap => wrap.Orientation == Orientation.Horizontal,
            StackPanel stack => stack.Orientation == Orientation.Horizontal,
            _ => false
        };
        var next = siblings.FirstOrDefault(item => across ? item.Box.Center.X > point.X : item.Box.Center.Y > point.Y);
        var edge = next.Id != null ? next.Box.TopLeft : siblings.Length == 0 ? origin :
            across ? siblings[^1].Box.TopRight : siblings[^1].Box.BottomLeft;
        var insertion = across ? new Rect(edge.X, origin.Y, 3, area.Height) : new Rect(origin.X, edge.Y, area.Width, 3);
        target = target with { Before = next.Id ?? "" };
        if (parent is DockPanel or WrapPanel || !size.HasValue)
        {
            overlay.Preview(insertion);
            return target;
        }
        var stackResolver = new DesignerSnapResolver(area, siblings, model.Zoom, options);
        var placement = stackResolver.Align(target, desired, margin, !across, across);
        overlay.Preview(insertion, placement.Vertical, placement.Horizontal, options.Grid ? area : null);
        return placement.Target;
    }

    internal Rect Resize(Control moving, DesignerTarget target, Rect bounds, (int X, int Y) handle, Vector delta,
        DesignerSnapOptions options, bool preview)
    {
        if (model.Script is not { } script || moving.GetVisualParent() is not Control parent || BoundsOf(parent) is not { } area)
        {
            return bounds;
        }
        if (!PrepareTarget(script, parent, area, moving, target))
        {
            return bounds;
        }
        var anchor = new Vector(handle.X < 0 ? 1 : 0, handle.Y < 0 ? 1 : 0);
        var maxWidth = moving.MaxWidth;
        var maxHeight = moving.MaxHeight;
        if (target.ContainerType(script) == "Canvas")
        {
            var content = area.Deflate(moving.Margin);
            maxWidth = Math.Min(maxWidth, handle.X < 0 ? bounds.Right - content.Left : content.Right - bounds.Left);
            if (model.UsesLayout || handle.Y < 0)
            {
                maxHeight = Math.Min(maxHeight, handle.Y < 0 ? bounds.Bottom - content.Top : content.Bottom - bounds.Top);
            }
        }
        else
        {
            if (parent is Grid && LayoutInformation.GetPreviousArrangeBounds(moving) is { } slot)
            {
                area = new Rect(area.X + slot.X, area.Y + slot.Y, slot.Width, slot.Height);
            }
            if (parent is Border frame)
            {
                area = area.Deflate(frame.BorderThickness).Deflate(frame.Padding);
            }
            var content = area.Deflate(moving.Margin);
            if (parent is Grid or Border or StackPanel { Orientation: Orientation.Vertical })
            {
                maxWidth = Math.Min(maxWidth, content.Width);
            }
            if (parent is Grid or Border or StackPanel { Orientation: Orientation.Horizontal })
            {
                maxHeight = Math.Min(maxHeight, content.Height);
            }
            var horizontal = moving.HorizontalAlignment switch
            {
                HorizontalAlignment.Left => 0,
                HorizontalAlignment.Right => 1,
                _ => .5
            };
            var vertical = moving.VerticalAlignment switch
            {
                VerticalAlignment.Top => 0,
                VerticalAlignment.Bottom => 1,
                _ => .5
            };
            if (parent is StackPanel stack)
            {
                if (stack.Orientation == Orientation.Horizontal)
                {
                    horizontal = 0;
                }
                else
                {
                    vertical = 0;
                }
            }
            anchor = new(horizontal, vertical);
        }
        var resolver = new DesignerSnapResolver(area, siblings, model.Zoom, options);
        var snap = resolver.Resize(bounds, handle, delta, new(moving.MinWidth, moving.MinHeight), new(maxWidth, maxHeight), anchor);
        if (preview)
        {
            overlay.Preview(snap.Bounds, snap.Vertical, snap.Horizontal, options.Grid ? area : null);
        }
        return snap.Bounds;
    }

    internal void EndGesture() => lastParent = lastMoving = null;

    private bool PrepareTarget(ScriptDocument script, Control parent, Rect area, Control? moving, DesignerTarget target)
    {
        if (lastParent == parent && lastMoving == moving && lastArea == area)
        {
            return true;
        }
        if (!DesignerHierarchy.Accepts(script, target, moving?.Tag is string id ? "Controls." + id : null))
        {
            return false;
        }
        lastParent = parent;
        lastMoving = moving;
        lastArea = area;
        var visible = new List<(string Id, Rect Box)>();
        foreach (var item in Items)
        {
            if (item == moving || item.Opacity <= 0 || item.Tag is not string key ||
                !target.IsSameParent(script, "Controls." + key) || BoundsOf(item) is not { } box)
            {
                continue;
            }
            if (!item.GetVisualAncestors().TakeWhile(ancestor => ancestor != host).OfType<Control>()
                .Any(ancestor => ancestor.Opacity <= 0 || ancestor.ClipToBounds &&
                    BoundsOf(ancestor) is { } bounds && !bounds.Intersects(box)))
            {
                visible.Add(("Controls." + key, box));
            }
        }
        visible.Reverse();
        siblings = [.. visible];
        return true;
    }

    private static (int Index, double Start, double Length) Track(double coordinate, IEnumerable<double> tracks, double spacing, double fallback, int span)
    {
        var index = 0;
        var start = 0d;
        (int Index, double Start, double Length) result = (0, 0, fallback);
        var remaining = 0;
        foreach (var length in tracks)
        {
            if (remaining > 0)
            {
                result.Length += spacing + length;
                if (--remaining == 0)
                {
                    break;
                }
                continue;
            }
            result = (index++, start, length);
            if (coordinate < start + length + spacing / 2)
            {
                remaining = span - 1;
                if (remaining <= 0)
                {
                    break;
                }
            }
            start += length + spacing;
        }
        return result;
    }
}
