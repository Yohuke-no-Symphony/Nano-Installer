using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class InspectorPane : UserControl
{
    internal InspectorPane()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
