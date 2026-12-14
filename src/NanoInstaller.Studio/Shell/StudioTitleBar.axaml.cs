using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

internal sealed partial class StudioTitleBar : UserControl
{
    /// <summary>Shows platform-specific shortcuts beside the corresponding menu commands.</summary>
    public StudioTitleBar()
    {
        AvaloniaXamlLoader.Load(this);
        var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        foreach (var (name, key, shift) in new[]
        {
            ("NewProject", Key.N, false), ("OpenProject", Key.O, false), ("SaveProject", Key.S, false),
            ("SaveProjectAs", Key.S, true), ("CloseProject", Key.W, false), ("ShowSettings", Key.OemComma, false),
            ("UndoEdit", Key.Z, false), ("RedoEdit", Key.Z, true), ("BuildProject", Key.B, false)
        })
        {
            this.FindControl<MenuItem>(name)!.InputGesture = new(key, shift ? modifier | KeyModifiers.Shift : modifier);
        }
    }
}
