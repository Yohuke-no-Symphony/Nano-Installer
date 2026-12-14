using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal static class PackagePaths
{
    internal static void Validate(string path)
    {
        if (WindowsPath.Relative(path) != path)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.CanonicalPath", "Non-canonical path: {0}", path);
        }
    }

    internal static void CheckEntries(IEnumerable<string> paths)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            Validate(path);
            if (!names.Add(path) || directories.Contains(path))
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.TargetCollision", "Conflicting target: {0}", path);
            }
            for (var index = path.IndexOf('/'); index >= 0; index = path.IndexOf('/', index + 1))
            {
                var parent = path[..index];
                if (names.Contains(parent))
                {
                    throw DiagnosticMessage.InvalidData("Diagnostic.DirectoryFileConflict", "File is also a directory: {0}", parent);
                }
                directories.Add(parent);
            }
        }
    }

    internal static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.LinkUnsupported", "Links are not supported: {0}", path);
        }
    }

    internal static FileStream Create(string root, string relative)
    {
        var parts = relative.Split('/');
        foreach (var part in parts[..^1])
        {
            root = Path.Combine(root, part);
            Directory.CreateDirectory(root);
            RejectLink(root);
        }
        return new FileStream(Path.Combine(root, parts[^1]), FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }
}
