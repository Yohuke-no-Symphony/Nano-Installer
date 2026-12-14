using System.Globalization;
using System.Text;

namespace NanoInstaller.Core;

internal static class ExpressionFunctions
{
    internal const int MAX_LENGTH = 1024 * 1024;
    private static string[] Units { get; } = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    internal static string FormatBytes(long bytes)
    {
        var index = 0;
        var value = (double)bytes;
        while (Math.Abs(value) >= 1024 && index < Units.Length - 1)
        {
            index++;
            value /= 1024;
        }
        return value.ToString("0.#", CultureInfo.InvariantCulture) + " " + Units[index];
    }

    internal static string Combine(string operation, string first, IEnumerable<string> rest)
    {
        var path = operation == "path";
        var builder = new StringBuilder(path ? first.Replace('/', '\\') : "");
        foreach (var value in rest)
        {
            if (value.Length == 0)
            {
                continue;
            }
            if (builder.Length > 0 && (!path || builder[^1] != '\\'))
            {
                Append(builder, path ? "\\" : first);
            }
            Append(builder, path ? value.Replace('/', '\\').TrimStart('\\') : value);
        }
        return builder.ToString();
    }

    internal static void Append(StringBuilder builder, string value)
    {
        if (value.Length > MAX_LENGTH - builder.Length)
        {
            throw new FormatException("Expanded expression is too large.");
        }
        builder.Append(value);
    }
}
