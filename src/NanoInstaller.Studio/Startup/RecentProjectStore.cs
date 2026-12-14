using System.Text.Json;

namespace NanoInstaller.Studio;

internal sealed class RecentProjectStore
{
    private const int LIMIT = 20;
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly string file;
    private readonly List<RecentProject> entries = [];

    internal RecentProjectStore(string directory)
    {
        file = Path.Combine(directory, "recent-projects.json");
        Refresh();
    }

    internal IReadOnlyList<RecentProject> Entries => entries;
    internal bool HasError { get; private set; }

    internal void Refresh()
    {
        try
        {
            using var stream = File.OpenRead(file);
            if (stream.Length > 256 * 1024)
            {
                HasError = true;
                return;
            }
            var records = JsonSerializer.Deserialize<RecentProject?[]>(stream) ?? [];
            var paths = new HashSet<string>(Paths);
            var valid = new List<RecentProject>();
            foreach (var record in records)
            {
                if (record != null && Normalize(record.Path) is { } path && paths.Add(path))
                {
                    valid.Add(record with { Path = path });
                    if (valid.Count == LIMIT)
                    {
                        break;
                    }
                }
            }
            entries.Clear();
            entries.AddRange(valid);
            HasError = false;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            if (!HasError)
            {
                entries.Clear();
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            HasError = true;
        }
    }

    internal void Remember(string path)
    {
        if (Normalize(path) is not { } normalized)
        {
            return;
        }
        entries.RemoveAll(entry => Paths.Equals(entry.Path, normalized));
        entries.Insert(0, new(normalized, DateTimeOffset.UtcNow));
        if (entries.Count > LIMIT)
        {
            entries.RemoveAt(LIMIT);
        }
        Save();
    }

    internal void Remove(string path)
    {
        if (entries.RemoveAll(entry => Paths.Equals(entry.Path, path)) > 0)
        {
            Save();
        }
    }

    private static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !path.EndsWith(".nsiw", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, entries);
                    stream.Flush(true);
                }
                File.Move(temporary, file, true);
            }
            finally
            {
                File.Delete(temporary);
            }
            HasError = false;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            HasError = true;
        }
    }
}
