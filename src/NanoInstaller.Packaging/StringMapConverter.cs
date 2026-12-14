using System.Text.Json;
using System.Text.Json.Serialization;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

/// <summary>Preserves ordinal case-insensitive property maps across package and receipt round trips.</summary>
public sealed class StringMapConverter : JsonConverter<Dictionary<string, string>>
{
    /// <inheritdoc/>
    public override Dictionary<string, string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException();
        }
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.GetString() is not { } key ||
                !reader.Read() || reader.TokenType != JsonTokenType.String || !values.TryAdd(key, reader.GetString()!))
            {
                throw new DiagnosticMessage("Diagnostic.PropertyMap", "Invalid property map.")
                    .CreateException(text => new JsonException(text));
            }
        }
        return values;
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Dictionary<string, string> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var pair in value.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteString(pair.Key, pair.Value);
        }
        writer.WriteEndObject();
    }
}
