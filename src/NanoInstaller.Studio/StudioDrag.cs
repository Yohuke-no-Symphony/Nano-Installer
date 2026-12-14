using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio;

internal static class StudioDrag
{
    internal static void Attach(ItemsControl host)
    {
        host.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
    }

    internal static void Insert(StudioViewModel model, string type)
    {
        if (model.CanEdit)
        {
            model.Mode = 1;
            model.AddControlCommand.Execute(type);
        }
    }

    private static void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not ItemsControl { DataContext: StudioViewModel { CanEdit: true } model } host ||
            !e.GetCurrentPoint(host).Properties.IsLeftButtonPressed || e.Source is not Visual source ||
            TopLevel.GetTopLevel(host) is not Window root)
        {
            return;
        }
        var item = FindItem(host, source);
        var key = item?.DataContext switch
        {
            string type when host is not ListBox && model.Toolbox.Contains(type) => type,
            StudioNode node when node.Section.Contains('.') && ProjectOutline.Group(node.Section) is "Controls" or "Pages" => node.Section,
            _ => null
        };
        if (key is null || item is null)
        {
            return;
        }

        e.Handled = true;
        if (host is ListBox)
        {
            host.Focus();
        }
        var toolbox = host is not ListBox;
        var cursor = host.Cursor;
        Cursor? dragCursor = null;
        DesignSurface? highlighted = null;
        var gesture = new StudioGesture(host, model, root, e.Pointer, e.GetPosition(root))
        {
            Moved = point =>
            {
                if (toolbox && !model.IsDesigner)
                {
                    model.Mode = 1;
                }
                var hit = root.InputHitTest(point) as Visual;
                if (toolbox)
                {
                    var target = SurfaceAt(hit, model);
                    if (target != highlighted)
                    {
                        highlighted?.Highlight(false);
                        highlighted = target;
                        highlighted?.Highlight(true);
                    }
                    target?.ShowPlacement(root, point, key);
                    host.Cursor = target is null ? Cursor.Default : dragCursor ??= new(StandardCursorType.DragCopy);
                }
                else
                {
                    host.Cursor = FindItem(host, hit) is null ? Cursor.Default : dragCursor ??= new(StandardCursorType.DragMove);
                }
            },
            Released = (point, dragged) =>
            {
                var hit = root.InputHitTest(point) as Visual;
                var target = FindItem(host, hit);
                if (!dragged)
                {
                    if (target == item)
                    {
                        if (toolbox)
                        {
                            Insert(model, key);
                        }
                        else
                        {
                            model.Select(key);
                        }
                    }
                    return;
                }
                if (toolbox)
                {
                    SurfaceAt(hit, model)?.Place(root, point, key);
                }
                else if (target?.DataContext is StudioNode node)
                {
                    if (ProjectOutline.Group(key) == "Controls" && model.Script is { } script)
                    {
                        if (ProjectOutline.Group(node.Section) == "Pages" && node.Section.Contains('.'))
                        {
                            model.Designer.Move(key, new("", ProjectOutline.Id(node.Section)));
                        }
                        else if (node.ControlType == "PageHost")
                        {
                            model.Designer.Move(key, new("", model.PageId));
                        }
                        else if (node.ControlType != null && DesignerHierarchy.IsContainer(script, node.Section) &&
                            root.TranslatePoint(point, target) is { } local && local.Y > target.Bounds.Height * .25 && local.Y < target.Bounds.Height * .75)
                        {
                            model.Designer.Move(key, new(ProjectOutline.Id(node.Section), script.Get(node.Section, "Page"), 12, 12));
                        }
                        else if (node.ControlType != null && !DesignerTarget.Current(script, node.Section).IsSameParent(script, key))
                        {
                            model.Designer.Move(key, DesignerTarget.Current(script, node.Section) with { Before = node.Section });
                        }
                        else
                        {
                            model.MoveBefore(key, node.Section);
                        }
                    }
                    else
                    {
                        model.MoveBefore(key, node.Section);
                    }
                }
            },
            Reset = () =>
            {
                host.Cursor = cursor;
                dragCursor?.Dispose();
                highlighted?.Highlight(false);
            }
        };
        gesture.Capture();
    }

    private static Control? FindItem(ItemsControl host, Visual? hit)
    {
        if (hit is null || !host.IsVisualAncestorOf(hit))
        {
            return null;
        }
        return hit.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(candidate => host is ListBox ? candidate is ListBoxItem : candidate is Button);
    }

    private static DesignSurface? SurfaceAt(Visual? hit, StudioViewModel model)
    {
        return hit?.GetSelfAndVisualAncestors().OfType<DesignSurface>()
            .FirstOrDefault(surface => surface.DataContext == model && surface.ContainsPreview(hit));
    }
}
