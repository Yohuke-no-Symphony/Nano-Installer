using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio;

internal sealed class OutlineDrag(ListBox outline, Border guide)
{
    private const double EDGE_SIZE = 30;
    private const double SCROLL_STEP = 14;
    private StudioGesture? gesture;
    private Cursor? move;
    private Cursor? denied;

    internal void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (gesture != null || outline.DataContext is not StudioViewModel { CanEdit: true } model ||
            TopLevel.GetTopLevel(outline) is not Window root)
        {
            return;
        }
        var properties = e.GetCurrentPoint(outline).Properties;
        var row = Row(e.Source as Visual);
        if (properties.IsRightButtonPressed)
        {
            outline.SelectedItem = row?.DataContext;
            return;
        }
        if (!properties.IsLeftButtonPressed || row?.DataContext is not StudioNode { IsGroup: false } source ||
            ProjectOutline.Group(source.Section) is not ("Controls" or "Pages"))
        {
            return;
        }

        e.Handled = true;
        outline.Focus();
        var previousCursor = outline.Cursor;
        var scroll = outline.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        var lastPoint = e.GetPosition(root);
        var direction = 0;
        StudioNode? anchor = null;
        var position = OutlineDropPosition.Before;
        OutlineDrop? drop = null;
        timer.Tick += Scroll;
        gesture = new(outline, model, root, e.Pointer, lastPoint)
        {
            Moved = (point, _) => Move(point),
            Released = (point, dragged, _) => Release(point, dragged),
            Reset = Reset
        };
        gesture.Capture();

        void Move(Point point)
        {
            lastPoint = point;
            var local = root.TranslatePoint(point, outline);
            direction = local is not { } p || !new Rect(outline.Bounds.Size).Contains(p) ? 0
                : p.Y < EDGE_SIZE ? -1 : p.Y > outline.Bounds.Height - EDGE_SIZE ? 1 : 0;
            if (direction == 0)
            {
                timer.Stop();
            }
            else if (!timer.IsEnabled)
            {
                timer.Start();
            }

            var target = Row(root.InputHitTest(point) as Visual);
            guide.IsVisible = false;
            if (target?.DataContext is not StudioNode node || root.TranslatePoint(point, target) is not { } hit)
            {
                outline.Cursor = Cursor.Default;
                return;
            }
            var zone = Zone(model, source, node, hit.Y / target.Bounds.Height);
            if (anchor != node || position != zone)
            {
                anchor = node;
                position = zone;
                drop = OutlineDrop.Resolve(model, source, node, zone);
            }
            if (drop == null)
            {
                outline.Cursor = denied ??= new(StandardCursorType.No);
                return;
            }
            outline.Cursor = move ??= new(StandardCursorType.DragMove);
            ShowGuide(target, node, zone);
        }

        void Scroll(object? timerSender, EventArgs args)
        {
            if (scroll == null || direction == 0)
            {
                timer.Stop();
                return;
            }
            var previous = scroll.Offset;
            scroll.Offset = previous.WithY(previous.Y + direction * SCROLL_STEP);
            if (scroll.Offset == previous)
            {
                timer.Stop();
                return;
            }
            outline.UpdateLayout();
            Move(lastPoint);
        }

        void Release(Point point, bool dragged)
        {
            var target = Row(root.InputHitTest(point) as Visual);
            if (target?.DataContext is not StudioNode node || root.TranslatePoint(point, target) is not { } hit)
            {
                return;
            }
            if (dragged)
            {
                var zone = Zone(model, source, node, hit.Y / target.Bounds.Height);
                model.ApplyOutlineDrop(OutlineDrop.Resolve(model, source, node, zone));
            }
            else if (node == source)
            {
                model.Select(source.Section);
            }
        }

        void Reset()
        {
            timer.Stop();
            timer.Tick -= Scroll;
            outline.Cursor = previousCursor;
            move?.Dispose();
            denied?.Dispose();
            move = null;
            denied = null;
            guide.IsVisible = false;
            gesture = null;
        }
    }

    private ListBoxItem? Row(Visual? hit)
    {
        return hit != null && outline.IsVisualAncestorOf(hit)
            ? hit.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() : null;
    }

    private static OutlineDropPosition Zone(StudioViewModel model, StudioNode source, StudioNode anchor, double fraction)
    {
        if (source.ControlType != null && (ProjectOutline.Group(anchor.Section) == "Pages" ||
            fraction is > .25 and < .75 && (anchor.ControlType == "PageHost" ||
                model.Script is { } script && DesignerHierarchy.IsContainer(script, anchor.Section))))
        {
            return OutlineDropPosition.Inside;
        }
        return fraction <= .5 ? OutlineDropPosition.Before : OutlineDropPosition.After;
    }

    private void ShowGuide(ListBoxItem row, StudioNode node, OutlineDropPosition position)
    {
        if (row.TranslatePoint(default, outline) is not { } origin)
        {
            return;
        }
        var inside = position == OutlineDropPosition.Inside;
        var left = node.Indent.Left + origin.X + 2;
        Canvas.SetLeft(guide, left);
        Canvas.SetTop(guide, origin.Y + (position == OutlineDropPosition.After ? row.Bounds.Height - 2 : 0));
        guide.Width = Math.Max(0, row.Bounds.Width - left - 2);
        guide.Height = inside ? row.Bounds.Height : 2;
        guide.CornerRadius = new(inside ? 5 : 0);
        guide.BorderThickness = new(inside ? 1.5 : 1);
        guide.IsVisible = true;
    }
}
