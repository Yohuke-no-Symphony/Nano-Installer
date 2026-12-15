using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace NanoInstaller.Engine;

/// <summary>Reads ownership metadata and checks that every path is confined to this product.</summary>
public static class InstallationState
{
    /// <summary>Reads a receipt for the directory, rejecting malformed or relocated state.</summary>
    public static InstallRecord? Read(string directory)
    {
        var path = InstallPaths.Child(directory, InstallPaths.RECEIPT);
        if (!File.Exists(path))
        {
            return null;
        }
        using var input = File.OpenRead(path);
        var record = JsonSerializer.Deserialize(input, EngineJson.Default.InstallRecord)
            ?? throw new InvalidDataException("Empty installation record.");
        Verify(record, directory, record.Id, record.AllUsers);
        return record;
    }

    /// <summary>Obtains the original record when removal was interrupted after staging.</summary>
    public static InstallRecord? InterruptedRemoval(string directory)
    {
        var change = InstallationEngine.ReadChange(directory);
        return change is { Next: null } ? change.Previous : null;
    }

    internal static void Verify(InstallRecord record, string directory, string id, bool allUsers)
    {
        if (record.Id != id || !string.Equals(record.Directory, directory, StringComparison.OrdinalIgnoreCase) ||
            record.AllUsers != allUsers || !record.Files.Contains(record.EntryPoint, StringComparer.OrdinalIgnoreCase) ||
            record.OwnedDirectories.Except(record.Directories, StringComparer.OrdinalIgnoreCase).Any() ||
            !record.Files.Contains(InstallPaths.UNINSTALLER, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Product, scope or directory does not match the installation record.");
        }
        foreach (var path in record.Files.Concat(record.Directories))
        {
            if (InstallPaths.IsReserved(InstallPaths.Relative(path)))
            {
                throw new InvalidDataException("Invalid ownership record.");
            }
            InstallPaths.Child(directory, path);
        }
        FileAssociationRegistration.Validate(record);
        _ = EnvironmentVariableChange.Entries(record);
        ProductDataCleanup.Validate(record);
    }

    internal static void Write<T>(string path, T value, JsonTypeInfo<T> type)
    {
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, type);
            stream.Flush(true);
        }
        File.Move(temporary, path);
    }
}
