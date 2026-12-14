using System.Text.Json;

namespace NanoInstaller.Studio;

internal sealed class StudioSettingsStore(string directory)
{
    private readonly string file = Path.Combine(directory, "settings.json");

    internal static string LocalDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "NanoInstaller", "Studio");

    internal StudioPreferences Load()
    {
        try
        {
            using var stream = File.OpenRead(file);
            if (stream.Length <= 65536)
            {
                return JsonSerializer.Deserialize<StudioPreferences>(stream)?.Normalize() ?? StudioPreferences.Default;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return StudioPreferences.Default;
        }
        return StudioPreferences.Default;
    }

    internal void Save(StudioPreferences settings)
    {
        Directory.CreateDirectory(directory);
        var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings.Normalize());
                stream.Flush(true);
            }
            File.Move(temporary, file, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
