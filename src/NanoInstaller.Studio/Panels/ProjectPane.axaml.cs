using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Interactivity;
using Avalonia.Input;

namespace NanoInstaller.Studio;

/// <summary>Hosts the virtualized project outline and its structural commands.</summary>
public sealed partial class ProjectPane : UserControl
{
    /// <summary>Connects the outline to local pointer sorting.</summary>
    public ProjectPane()
    {
        AvaloniaXamlLoader.Load(this);
        var outline = this.FindControl<ListBox>("Outline")!;
        StudioDrag.Attach(outline);
        outline.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (DataContext is StudioViewModel model && e.Key is not (Key.Up or Key.Down))
            {
                model.Designer.HandleKey(e);
            }
        }, RoutingStrategies.Tunnel);
        outline.SelectionChanged += (_, _) =>
        {
            if (outline.SelectedItem is StudioNode node)
            {
                outline.ScrollIntoView(node);
            }
        };
    }
}
