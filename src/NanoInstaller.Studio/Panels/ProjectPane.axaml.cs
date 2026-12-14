using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
        var search = this.FindControl<TextBox>("OutlineSearch")!;
        var drag = new OutlineDrag(outline, this.FindControl<Border>("OutlineGuide")!);
        outline.AddHandler(PointerPressedEvent, drag.OnPressed, RoutingStrategies.Tunnel);
        outline.ContextMenu!.Opening += (_, e) =>
        {
            e.Cancel = DataContext is not StudioViewModel { CanEdit: true } model || outline.SelectedItem == null ||
                !(model.CanAdd || model.IsCollection || model.CanDelete);
        };
        search.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && DataContext is StudioViewModel model && model.OutlineSearch.Length > 0)
            {
                e.Handled = true;
                model.ClearOutlineSearchCommand.Execute(null);
            }
        }, RoutingStrategies.Tunnel);
        outline.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (outline.SelectedItem is not StudioNode || DataContext is not StudioViewModel model)
            {
                return;
            }
            if (e.Key == Key.Delete && model.CanDelete && model.CanEdit)
            {
                e.Handled = true;
                model.RemoveCommand.Execute(null);
            }
            else if (e.Key is not (Key.Up or Key.Down))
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
        outline.PropertyChanged += (_, e) =>
        {
            if (e.Property == ItemsControl.ItemsSourceProperty && DataContext is StudioViewModel { Selected: { } selected } model)
            {
                var match = Array.IndexOf(model.VisibleNodes, selected);
                outline.SetCurrentValue(SelectingItemsControl.SelectedIndexProperty, match);
            }
        };
    }

    private async void OnAdd(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StudioViewModel { CanEdit: true } model && TopLevel.GetTopLevel(this) is Window owner)
        {
            await new OutlineAddDialog(new(model)).ShowDialog(owner);
        }
    }
}
