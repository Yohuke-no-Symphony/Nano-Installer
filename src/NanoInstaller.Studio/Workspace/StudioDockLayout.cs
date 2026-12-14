using System.Text.Json;

namespace NanoInstaller.Studio;

internal sealed record StudioDockLayout(int Version, StudioDockNode Root, string[] Hidden)
{
    internal const int CURRENT_VERSION = 1;
    private const int MAX_BYTES = 64 * 1024;
    private static readonly JsonSerializerOptions serializer = new() { MaxDepth = 20, WriteIndented = true };

    internal static StudioDockLayout Default => new(CURRENT_VERSION, StudioDockNode.Default, []);

    internal bool IsValid(IEnumerable<string> ids)
    {
        var remaining = ids.ToHashSet(StringComparer.Ordinal);
        return Version == CURRENT_VERSION && Root is not null && Hidden is not null
            && Root.Validate(remaining) && !remaining.Contains("Editor")
            && Hidden.All(remaining.Remove) && remaining.Count == 0;
    }

    internal static StudioDockLayout Load(string path, IEnumerable<string> ids)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length <= MAX_BYTES && JsonSerializer.Deserialize<StudioDockLayout>(stream, serializer) is { } layout
                && layout.IsValid(ids))
            {
                return layout;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return Default;
        }
        return Default;
    }

    internal void Save(string path)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(this, serializer));
                File.Move(temporary, path, true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine(error);
        }
    }
}
