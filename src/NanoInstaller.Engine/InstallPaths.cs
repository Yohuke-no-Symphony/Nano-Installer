namespace NanoInstaller.Engine;

/// <summary>Windows installation paths, checked independently of the packaging host.</summary>
public static class InstallPaths
{
    public const string RECEIPT = ".nano-install.json";
    public const string WORKSPACE = ".nano-transaction";
    public const string UNINSTALLER = "Uninstall.exe";
    public const string LEGACY = "install-state.ini";

    /// <summary>Checks every relative path segment before it is used as a file or shortcut.</summary>
    public static string Relative(string value) => Core.WindowsPath.Relative(value);

    /// <summary>Normalizes an absolute target without following junctions or symlinks.</summary>
    public static string Root(string value)
    {
        if (!Path.IsPathFullyQualified(value) || value.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new InvalidDataException("A local, absolute installation path is required.");
        }
        var result = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        if (result == Path.GetPathRoot(result))
        {
            throw new InvalidDataException("A drive root cannot be an installation directory.");
        }
        if (OperatingSystem.IsWindows())
        {
            Relative(result[Path.GetPathRoot(result)!.Length..]);
        }
        for (var current = new DirectoryInfo(result); current != null; current = current.Parent)
        {
            RejectLink(current.FullName);
        }
        return result;
    }

    /// <summary>Resolves a child without following links introduced under the installation root.</summary>
    public static string Child(string root, string relative)
    {
        var path = root;
        foreach (var segment in Relative(relative).Split('/'))
        {
            path = Path.Combine(path, segment);
            RejectLink(path);
        }
        return path;
    }

    internal static void RejectLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Symbolic links and junctions are not allowed: {path}");
            }
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    internal static bool IsReserved(string path) =>
        path.Split('/')[0].ToUpperInvariant() is ".NANO-TRANSACTION" or ".NANO-INSTALL.JSON" or "INSTALL-STATE.INI";

    internal static void RemoveEmpty(string path)
    {
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
        {
            Directory.Delete(path);
        }
    }
}
