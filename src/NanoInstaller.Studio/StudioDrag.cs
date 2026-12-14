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
        if (item?.DataContext is not string key || !model.Toolbox.Contains(key))
        {
            return;
        }

        e.Handled = true;
        var cursor = host.Cursor;
        Cursor? dragCursor = null;
        DesignSurface? highlighted = null;
        var gesture = new StudioGesture(host, model, root, e.Pointer, e.GetPosition(root))
        {
            Moved = (point, modifiers) =>
            {
                if (!model.IsDesigner)
                {
                    model.Mode = 1;
                }
                var target = SurfaceAt(root.InputHitTest(point) as Visual, model);
                if (target != highlighted)
                {
                    highlighted?.Highlight(false);
                    highlighted = target;
                    highlighted?.Highlight(true);
                }
                target?.ShowPlacement(root, point, key, modifiers);
                host.Cursor = target is null ? Cursor.Default : dragCursor ??= new(StandardCursorType.DragCopy);
            },
            Released = (point, dragged, modifiers) =>
            {
                var hit = root.InputHitTest(point) as Visual;
                if (dragged)
                {
                    SurfaceAt(hit, model)?.Place(root, point, key, modifiers);
                }
                else if (FindItem(host, hit) == item)
                {
                    Insert(model, key);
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
        return hit.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault();
    }

    private static DesignSurface? SurfaceAt(Visual? hit, StudioViewModel model)
    {
        return hit?.GetSelfAndVisualAncestors().OfType<DesignSurface>()
            .FirstOrDefault(surface => surface.DataContext == model && surface.ContainsPreview(hit));
    }
}
