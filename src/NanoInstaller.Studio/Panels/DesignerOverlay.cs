using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NanoInstaller.Studio;

internal sealed class DesignerOverlay : Control
{
    /// <summary>Creates a passive drawing layer for the editable preview.</summary>
    public DesignerOverlay()
    {
    }

    private static readonly IBrush accent = Brush.Parse("#3577ED");
    private static readonly IBrush tint = Brush.Parse("#253577ED");
    private static readonly IBrush guide = Brush.Parse("#D941AA");
    private static readonly IBrush grid = Brush.Parse("#393577ED");
    private Rect? selection;
    internal Rect? PreviewBounds { get; private set; }
    private bool resizable;
    private double scale = 1;
    private double? vertical;
    private double? horizontal;
    private Rect? gridArea;

    internal void Select(Rect? bounds, bool allowResize, double zoom)
    {
        if (selection == bounds && resizable == allowResize && zoom == scale)
        {
            return;
        }
        selection = bounds;
        resizable = allowResize;
        scale = Math.Max(.3, zoom);
        InvalidateVisual();
    }

    internal void Preview(Rect? area, double? x = null, double? y = null, Rect? gridBounds = null)
    {
        PreviewBounds = area;
        vertical = x;
        horizontal = y;
        gridArea = gridBounds;
        InvalidateVisual();
    }

    private void DrawGrid(DrawingContext context, Rect area)
    {
        var clip = area.Intersect(new Rect(Bounds.Size));
        if (clip.Width <= 0 || clip.Height <= 0)
        {
            return;
        }
        var pen = new Pen(grid, .75 / scale);
        const double STEP = DesignerSnapResolver.GRID_STEP;
        var x = area.X + Math.Ceiling((clip.X - area.X) / STEP) * STEP;
        var y = area.Y + Math.Ceiling((clip.Y - area.Y) / STEP) * STEP;
        for (; x <= clip.Right; x += STEP)
        {
            context.DrawLine(pen, new(x, clip.Top), new(x, clip.Bottom));
        }
        for (; y <= clip.Bottom; y += STEP)
        {
            context.DrawLine(pen, new(clip.Left, y), new(clip.Right, y));
        }
    }

    internal (int X, int Y) HitHandle(Point point)
    {
        if (resizable && selection is { } area)
        {
            foreach (var handle in Handles(area))
            {
                if (handle.Box.Inflate(2 / scale).Contains(point))
                {
                    return (handle.X, handle.Y);
                }
            }
        }
        return default;
    }

    private IEnumerable<(int X, int Y, Rect Box)> Handles(Rect area)
    {
        var radius = 4 / scale;
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (x != 0 || y != 0)
                {
                    yield return (x, y, new(area.Center.X + x * area.Width / 2 - radius,
                        area.Center.Y + y * area.Height / 2 - radius, radius * 2, radius * 2));
                }
            }
        }
    }

    /// <summary>Draws the selected bounds, grips and transient layout hints without intercepting input.</summary>
    public override void Render(DrawingContext context)
    {
        var pen = new Pen(accent, 1.5 / scale);
        if (PreviewBounds is { } hint)
        {
            if (gridArea is { } area)
            {
                DrawGrid(context, area);
            }
            context.DrawRectangle(tint, pen, hint);
            var markers = new Pen(guide, 1 / scale);
            if (vertical is { } x)
            {
                context.DrawLine(markers, new(x, 0), new(x, Bounds.Height));
            }
            if (horizontal is { } y)
            {
                context.DrawLine(markers, new(0, y), new(Bounds.Width, y));
            }
        }
        else if (selection is { } bounds)
        {
            context.DrawRectangle(null, pen, bounds);
            if (resizable)
            {
                foreach (var handle in Handles(bounds))
                {
                    context.DrawRectangle(Brushes.White, pen, handle.Box, 1, 1);
                }
            }
        }
    }
}
