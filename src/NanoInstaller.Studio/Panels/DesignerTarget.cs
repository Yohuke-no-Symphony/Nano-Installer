using Avalonia.Layout;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed record DesignerTarget(string Parent, string Page, int X = 0, int Y = 0, int Column = 0, int Row = 0, string? Before = null)
{
    internal HorizontalAlignment? Horizontal { get; init; }
    internal VerticalAlignment? Vertical { get; init; }

    internal void ApplyAlignment(ScriptDocument script, string section)
    {
        if (Horizontal is { } horizontal)
        {
            script.Set(section, "HorizontalAlignment", horizontal.ToString());
        }
        if (Vertical is { } vertical)
        {
            script.Set(section, "VerticalAlignment", vertical.ToString());
        }
    }

    internal static DesignerTarget Current(ScriptDocument script, string section)
    {
        return new(script.Get(section, "Parent"), script.Get(section, "Page"), Number("X"), Number("Y"), Number("Column"), Number("Row"));

        int Number(string key) => int.TryParse(script.Get(section, key), out var number) ? number : 0;
    }

    internal string ContainerType(ScriptDocument script) => Parent.Length == 0
        ? ProjectOutline.UsesLayout(script) ? "StackPanel" : "Canvas"
        : script.Get("Controls." + Parent, "Type");

    internal bool IsSameParent(ScriptDocument script, string section) =>
        script.Get(section, "Parent").Equals(Parent, StringComparison.OrdinalIgnoreCase) &&
        script.Get(section, "Page").Equals(Page, StringComparison.OrdinalIgnoreCase);
}
