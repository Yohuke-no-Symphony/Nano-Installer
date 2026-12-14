using System.Globalization;
using Avalonia.Data.Converters;

namespace NanoInstaller.Studio;

internal sealed class OutputLineConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        return values is [StudioOutputLine line, StudioLabels labels] ? line.Format(labels) : "";
    }
}
