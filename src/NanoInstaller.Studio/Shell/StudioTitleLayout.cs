using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio;

internal sealed class StudioTitleLayout : Panel
{
    private const double GAP = 10;
    private Control MenuArea => Children[0];
    private Control Caption => Children[1];
    private Control Actions => Children[2];

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        MenuArea.Measure(availableSize);
        Actions.Measure(availableSize);
        var occupied = MenuArea.DesiredSize.Width + Actions.DesiredSize.Width + 2 * GAP;
        Caption.Measure(new(Math.Max(0, availableSize.Width - occupied), availableSize.Height));
        return new(occupied + Caption.DesiredSize.Width, Children.Max(control => control.DesiredSize.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var menuWidth = MenuArea.DesiredSize.Width;
        var actionsStart = finalSize.Width - Actions.DesiredSize.Width;
        var width = Math.Min(Caption.DesiredSize.Width, Math.Max(0, actionsStart - menuWidth - GAP * 2));
        var insets = this.FindAncestorOfType<StudioTitleBar>() is { } bar ? bar.Margin + bar.Padding : default;
        var ideal = (finalSize.Width - width + insets.Right - insets.Left) / 2;
        var start = Math.Clamp(ideal, menuWidth + GAP, Math.Max(menuWidth + GAP, actionsStart - width - GAP));
        MenuArea.Arrange(new(0, 0, menuWidth, finalSize.Height));
        Caption.Arrange(new(start, 0, width, finalSize.Height));
        Actions.Arrange(new(actionsStart, 0, Actions.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
