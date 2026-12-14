using System.Globalization;
using Avalonia.Data.Converters;

namespace NanoInstaller.Studio;

internal sealed class SectionIdConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string section ? ProjectOutline.Id(section) : "";

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
