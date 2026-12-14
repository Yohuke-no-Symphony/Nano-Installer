using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace NanoInstaller.Studio;

internal static class LanguagePackReader
{
    internal static LanguagePack Read(string path)
    {
        using var input = File.OpenRead(path);
        return Read(input);
    }

    internal static LanguagePack Read(Stream input)
    {
        using var document = JsonDocument.Parse(input, new() { AllowDuplicateProperties = false });
        var root = document.RootElement;
        var id = Required("LanguageID");
        var name = Required("LanguageName");
        if (id.Equals("System", StringComparison.OrdinalIgnoreCase) || !root.TryGetProperty("Strings", out var strings)
            || strings.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Invalid language pack metadata.");
        }
        var culture = CultureInfo.GetCultureInfo(id);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in strings.EnumerateObject())
        {
            if (string.IsNullOrWhiteSpace(item.Name) || item.Value.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.Value.GetString()))
            {
                throw new InvalidDataException($"Invalid translation: {item.Name}");
            }
            var value = item.Value.GetString()!;
            CompositeFormat.Parse(value);
            values.Add(item.Name, value);
        }
        return new(new(culture.Name, name), values.ToFrozenDictionary(StringComparer.Ordinal));

        string Required(string key)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(key, out var item)
                || item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                throw new InvalidDataException($"Invalid language pack field: {key}");
            }
            return item.GetString()!;
        }
    }
}
