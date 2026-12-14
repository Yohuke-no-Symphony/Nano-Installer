using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class OutlineAddDialog : Window
{
    internal OutlineAddDialog(OutlineAddViewModel model)
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = model;
        model.Added += Close;
        Closed += (_, _) => model.Added -= Close;
        Opened += (_, _) =>
        {
            var identifier = this.FindControl<TextBox>("Identifier")!;
            identifier.Focus();
            identifier.SelectAll();
        };
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
