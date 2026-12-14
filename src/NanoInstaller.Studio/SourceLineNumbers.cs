using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Styling;

namespace NanoInstaller.Studio;

/// <summary>Draws only the visible DSL source line numbers inside the scrollable editor.</summary>
public sealed class SourceLineNumbers : Control
{
    private static readonly IBrush lineColor = Brush.Parse("#8090AC");
    private static readonly IBrush currentColor = Brush.Parse("#365ACD");
    private static readonly IBrush activeDark = Brush.Parse("#AFC6FF");
    private ScrollViewer? scroll;
    private TextPresenter? presenter;
    private int lineCount;
    private int activeLine;

    internal void Attach(TextPresenter text, ScrollViewer viewport)
    {
        if (scroll is not null)
        {
            scroll.ScrollChanged -= OnScroll;
        }
        scroll = viewport;
        presenter = text;
        scroll.ScrollChanged += OnScroll;
        InvalidateVisual();
    }

    internal void Update(int count, int current)
    {
        lineCount = count;
        activeLine = current;
        InvalidateVisual();
    }

    private void OnScroll(object? sender, ScrollChangedEventArgs args) => InvalidateVisual();

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (presenter is null || scroll is null || !(presenter.LineHeight > 0))
        {
            return;
        }
        var selected = ActualThemeVariant == ThemeVariant.Dark ? activeDark : currentColor;
        var height = presenter.LineHeight;
        var start = (int)Math.Floor(scroll.Offset.Y / height);
        var end = Math.Min(lineCount, start + (int)Math.Ceiling(Bounds.Height / height) + 1);
        var typeface = new Typeface(presenter.FontFamily);
        for (var index = start; index < end; index++)
        {
            var label = new FormattedText((index + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, presenter.FontSize, index + 1 == activeLine ? selected : lineColor);
            var baseline = index * height - scroll.Offset.Y + (height - label.Height) / 2;
            context.DrawText(label, new(Bounds.Width - 8 - label.Width, baseline));
        }
    }
}
