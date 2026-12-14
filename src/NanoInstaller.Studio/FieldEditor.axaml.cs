using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Studio;

/// <summary>Edits schema fields for both the form and the designer inspector.</summary>
public sealed partial class FieldEditor : UserControl
{
    /// <summary>Loads the field editor.</summary>
    public FieldEditor()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
