using System.Globalization;
using Avalonia.Data.Converters;

namespace NanoInstaller.Studio;

internal sealed class ToolboxLabelConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        return values is [string type, StudioLabels labels] ? labels.ControlName(type) : "";
    }
}
