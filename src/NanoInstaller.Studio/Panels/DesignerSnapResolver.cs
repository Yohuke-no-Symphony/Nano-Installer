using Avalonia;
using Avalonia.Layout;

namespace NanoInstaller.Studio;

internal sealed class DesignerSnapResolver(Rect area, (string Id, Rect Box)[] siblings, double zoom, DesignerSnapOptions options)
{
    internal const double GRID_STEP = 8;
    private const double SCREEN_TOLERANCE = 4;
    private readonly double tolerance = SCREEN_TOLERANCE / zoom;

    internal DesignerSnapResult Move(Rect desired, Thickness margin = default, bool expandable = false)
    {
        var x = MoveAxis(desired.X, desired.Width, area.X + margin.Left, area.Right - margin.Right, true);
        var y = MoveAxis(desired.Y, desired.Height, area.Y + margin.Top, expandable ? double.PositiveInfinity : area.Bottom - margin.Bottom, false);
        return new(new Rect(x.Start, y.Start, desired.Width, desired.Height), x.Line, y.Line);
    }

    private (double Start, double? Line) MoveAxis(double desired, double length, double minimum, double end, bool x)
    {
        var (snapped, line) = Snap(desired, length, x);
        var start = minimum + Math.Clamp(Math.Round(snapped - minimum), 0, Math.Max(0, Math.Floor(end - minimum - length)));
        return (start, Math.Abs(start - snapped) <= .5 ? line : null);
    }

    internal DesignerSnapResult Resize(Rect original, (int X, int Y) handle, Vector delta, Size minimum, Size maximum, Vector anchor)
    {
        var x = ResizeAxis(original.X, original.Width, handle.X, delta.X, minimum.Width, maximum.Width, anchor.X, true);
        var y = ResizeAxis(original.Y, original.Height, handle.Y, delta.Y, minimum.Height, maximum.Height, anchor.Y, false);
        return new(new Rect(x.Start, y.Start, x.Length, y.Length), x.Line, y.Line);
    }

    private (double Start, double Length, double? Line) ResizeAxis(double start, double length, int handle, double delta,
        double minimum, double maximum, double anchor, bool x)
    {
        if (handle == 0)
        {
            return (start, length, null);
        }
        const double MAX_SIZE = 65534;
        minimum = Math.Clamp(Math.Ceiling(minimum), 1, MAX_SIZE);
        maximum = Math.Clamp(Math.Floor(maximum), minimum, MAX_SIZE);
        var anchorPosition = start + length * anchor;
        var movement = (handle < 0 ? 0 : 1) - anchor;
        var sizeDelta = movement == 0 ? delta * handle : delta / movement;
        var requested = Math.Clamp(length + sizeDelta, minimum, maximum);
        double? line = null;
        if (movement != 0)
        {
            var candidate = Snap(anchorPosition + requested * movement, 0, x);
            requested = (candidate.Start - anchorPosition) / movement;
            line = candidate.Line;
        }
        var result = Math.Clamp(Math.Round(requested), minimum, maximum);
        return (anchorPosition - result * anchor, result, Math.Abs(result - requested) <= .5 ? line : null);
    }

    internal (DesignerTarget Target, double? Vertical, double? Horizontal) Align(DesignerTarget target,
        Rect desired, Thickness margin, bool allowX, bool allowY)
    {
        var slot = area.Deflate(margin);
        var x = allowX ? Alignment(desired.X, slot.X, slot.Width, desired.Width, true) : default;
        var y = allowY ? Alignment(desired.Y, slot.Y, slot.Height, desired.Height, false) : default;
        return (target with
        {
            Horizontal = x.Index switch
            {
                0 => HorizontalAlignment.Left,
                1 => HorizontalAlignment.Center,
                2 => HorizontalAlignment.Right,
                _ => null
            },
            Vertical = y.Index switch
            {
                0 => VerticalAlignment.Top,
                1 => VerticalAlignment.Center,
                2 => VerticalAlignment.Bottom,
                _ => null
            }
        }, x.Line, y.Line);
    }

    private (int? Index, double? Line) Alignment(double desired, double start, double available, double length, bool x)
    {
        var step = (available - length) / 2;
        if (step <= 0)
        {
            return default;
        }
        var (snapped, line) = Snap(desired, length, x, start, step);
        if (!line.HasValue)
        {
            return default;
        }
        return ((int)Math.Round((snapped - start) / step), line);
    }

    private (double Start, double? Line) Snap(double desired, double length, bool x, double slotStart = 0, double slotStep = 0)
    {
        double? marker = null;
        var best = tolerance;
        var result = desired;
        if (options.Container)
        {
            ConsiderBox(area);
        }
        if (options.Controls)
        {
            foreach (var (_, box) in siblings)
            {
                ConsiderBox(box);
            }
        }
        if (marker == null && options.Grid)
        {
            var origin = x ? area.X : area.Y;
            Consider(origin + Math.Round((desired - origin) / GRID_STEP) * GRID_STEP, 0);
        }
        return (result, marker);

        void ConsiderBox(Rect box)
        {
            var start = x ? box.X : box.Y;
            var extent = x ? box.Width : box.Height;
            for (var index = 0; index < 3; index++)
            {
                var line = start + extent * index / 2;
                Consider(line, 0);
                if (length > 0)
                {
                    Consider(line, length / 2);
                    Consider(line, length);
                }
            }
        }

        void Consider(double line, double offset)
        {
            var candidate = line - offset;
            if (slotStep > 0)
            {
                var legal = slotStart + Math.Clamp(Math.Round((candidate - slotStart) / slotStep), 0, 2) * slotStep;
                if (Math.Abs(legal - candidate) > .5)
                {
                    return;
                }
                candidate = legal;
            }
            var distance = Math.Abs(desired - candidate);
            if (distance < best || marker == null && distance <= best)
            {
                best = distance;
                result = candidate;
                marker = line;
            }
        }
    }
}
