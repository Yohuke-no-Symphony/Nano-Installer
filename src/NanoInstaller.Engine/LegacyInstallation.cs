namespace NanoInstaller.Engine;

/// <summary>Reads the install scope and shortcut ownership recorded by previous NSIS packages.</summary>
public sealed record LegacyInstallation(bool AllUsers, bool DesktopShortcut, string? Language)
{
    /// <summary>Recognizes only complete installations whose state is consistent with the registry.</summary>
    public static LegacyInstallation? Detect(string directory, bool allUsers)
    {
        var path = InstallPaths.Child(directory, InstallPaths.LEGACY);
        if (!File.Exists(path))
        {
            return null;
        }
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var installSection = false;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                installSection = line.Equals("[Install]", StringComparison.OrdinalIgnoreCase);
            }
            else if (installSection && line.IndexOf('=') is var index && index > 0)
            {
                fields[line[..index].Trim()] = line[(index + 1)..].Trim();
            }
        }
        if (fields.GetValueOrDefault("Mode") != (allUsers ? "AllUsers" : "CurrentUser") ||
            !File.Exists(InstallPaths.Child(directory, InstallPaths.UNINSTALLER)))
        {
            throw new InvalidDataException("Legacy installation scope or uninstaller is invalid.");
        }
        return new(allUsers, fields.GetValueOrDefault("DesktopShortcut") == "1", fields.GetValueOrDefault("Language"));
    }
}
