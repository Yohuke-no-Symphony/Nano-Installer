using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class SaveTemplateDialog : Window
{
    internal SaveTemplateDialog(SaveTemplateViewModel model)
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = model;
        model.Saved += Close;
        Closed += (_, _) => model.Saved -= Close;
        Closing += (_, args) => args.Cancel = model.Saving;
        Opened += (_, _) =>
        {
            var name = this.FindControl<TextBox>("TemplateName")!;
            name.Focus();
            name.SelectAll();
        };
    }

    private void OnCancel(object? sender, RoutedEventArgs args) => Close();
}
