using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class SnapTools : UserControl
{
    /// <summary>Shows the three independent designer snap preferences.</summary>
    public SnapTools()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
