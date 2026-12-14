using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class EditorPane : UserControl, IDisposable
{
    private readonly StudioViewModel model;
    private readonly Grid area;
    private readonly SourceEditor editor;
    private readonly DesignSurface designer;

    internal EditorPane(StudioViewModel model)
    {
        this.model = model;
        AvaloniaXamlLoader.Load(this);
        DataContext = model;
        area = this.FindControl<Grid>("WorkArea")!;
        editor = this.FindControl<SourceEditor>("SourceArea")!;
        designer = this.FindControl<DesignSurface>("Designer")!;
        model.Designer.ConfirmDelete = ConfirmDeleteAsync;
        model.Navigate += editor.GoTo;
        model.PropertyChanged += OnModelChanged;
        Refresh();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(StudioViewModel.Mode) or nameof(StudioViewModel.Split))
        {
            editor.CloseCompletion();
            Refresh();
        }
    }

    private async Task<bool> ConfirmDeleteAsync(string[] sections)
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return false;
        }
        var labels = model.Labels;
        var cancel = new Button { Content = labels.Cancel, IsCancel = true };
        var remove = new Button { Content = labels.Remove, Classes = { "primary" } };
        var list = new ListBox { ItemsSource = sections, MaxHeight = 260 };
        var dialog = new Window
        {
            Title = labels.Remove,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 430,
            SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new(20), Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = labels.Pick("Delete these items and their references?", "删除以下项目及相关引用？", "以下の項目と参照を削除しますか？"),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    },
                    list,
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, remove }
                    }
                }
            }
        };
        cancel.Click += (_, _) => dialog.Close(false);
        remove.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(window);
    }

    private void Refresh()
    {
        var columns = area.ColumnDefinitions;
        columns[0].Width = model.IsDesigner ? GridLength.Star : new(0);
        columns[1].Width = model.IsDesigner && model.Split ? new(5) : new(0);
        columns[2].Width = model.ShowSource ? GridLength.Star : new(0);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        model.Designer.ConfirmDelete = null;
        model.Navigate -= editor.GoTo;
        model.PropertyChanged -= OnModelChanged;
        designer.Dispose();
    }
}
