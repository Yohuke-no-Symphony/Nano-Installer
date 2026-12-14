using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

/// <summary>Displays controls that can be inserted or placed on a preview.</summary>
public sealed partial class ToolboxPane : UserControl
{
    /// <summary>Enables local pointer placement without a platform drag session.</summary>
    public ToolboxPane()
    {
        AvaloniaXamlLoader.Load(this);
        StudioDrag.Attach(this.FindControl<ItemsControl>("Toolbox")!);
    }

    private void OnGridSizeChanged(object? sender, SizeChangedEventArgs args)
    {
        const double MIN_COLUMN_WIDTH = 130;
        if (sender is UniformGrid grid)
        {
            grid.Columns = Math.Clamp((int)(args.NewSize.Width / MIN_COLUMN_WIDTH), 1, 4);
        }
    }

    private void OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StudioViewModel model && sender is Button { DataContext: string type })
        {
            StudioDrag.Insert(model, type);
        }
    }
}
