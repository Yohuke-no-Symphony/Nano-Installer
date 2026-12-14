using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class OutputPane : UserControl
{
    internal OutputPane()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
