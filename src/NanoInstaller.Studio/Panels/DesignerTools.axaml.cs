using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class DesignerTools : UserControl
{
    /// <summary>Initializes the selection toolbar.</summary>
    public DesignerTools()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
