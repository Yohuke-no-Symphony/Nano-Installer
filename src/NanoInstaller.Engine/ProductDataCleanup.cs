using NanoInstaller.Core;

namespace NanoInstaller.Engine;

internal static class ProductDataCleanup
{
    private const int MAX_DEPTH = 256;

    internal static void Validate(InstallRecord record)
    {
        if (record.UninstallActions == null || record.CleanupText == null)
        {
            throw new InvalidDataException("Invalid uninstall information.");
        }
        if (record.UninstallActions.Length == 0)
        {
            return;
        }
        if (string.IsNullOrEmpty(record.Id) || !char.IsAsciiLetterOrDigit(record.Id[0]) ||
            record.Id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-' or '.')))
        {
            throw new InvalidDataException("Invalid product identifier.");
        }
        InstallPaths.Relative(record.Id);
        foreach (var action in record.UninstallActions)
        {
            if (action?.Values == null ||
                !action.Get("Type").Equals("RemoveDirectory", StringComparison.OrdinalIgnoreCase) ||
                !action.Get("Root").Equals("ProductAppData", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(action.Get("Target")))
            {
                throw new InvalidDataException("Invalid product data cleanup action.");
            }
            WindowsPath.CleanupTarget(action.Get("Target"));
        }
    }

    internal static string[] Targets(InstallRecord record, string applicationData)
    {
        Validate(record);
        var root = InstallPaths.Child(InstallPaths.Root(applicationData), record.Id);
        if (Contains(root, record.Directory) || Contains(record.Directory, root))
        {
            throw new InvalidDataException("Product data and the installation directory overlap.");
        }
        return record.UninstallActions.Select(item => item.Get("Target"))
            .Select(target => target == "." ? root : InstallPaths.Child(root, target))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static bool Contains(string parent, string path) =>
        string.Equals(parent, path, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static void Remove(string target, Func<string, IDisposable>? pin)
    {
        var directory = new DirectoryInfo(InstallPaths.Root(target));
        try
        {
            if ((File.GetAttributes(target) & FileAttributes.Directory) == 0)
            {
                throw new InvalidDataException("Expected a directory.");
            }
        }
        catch (FileNotFoundException)
        {
            return;
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }
        var parents = new Stack<string>();
        for (var parent = directory.Parent; parent?.Parent != null; parent = parent.Parent)
        {
            parents.Push(parent.FullName);
        }
        var handles = new Stack<IDisposable>();
        try
        {
            if (pin != null)
            {
                foreach (var path in parents)
                {
                    handles.Push(pin(path));
                    InstallPaths.RejectLink(path);
                }
            }
            Visit(directory, pin, false, 0);
            Visit(directory, pin, true, 0);
        }
        finally
        {
            foreach (var handle in handles)
            {
                handle.Dispose();
            }
        }
    }

    private static void Visit(DirectoryInfo directory, Func<string, IDisposable>? pin, bool remove, int depth)
    {
        if (depth > MAX_DEPTH)
        {
            throw new InvalidDataException($"Too many nested folders at {directory.FullName}.");
        }
        using (pin?.Invoke(directory.FullName))
        {
            InstallPaths.RejectLink(directory.FullName);
            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                InstallPaths.Relative(item.Name);
                InstallPaths.RejectLink(item.FullName);
                if (item is DirectoryInfo child)
                {
                    Visit(child, pin, remove, depth + 1);
                }
                else if (remove)
                {
                    File.Delete(item.FullName);
                }
            }
        }
        if (remove)
        {
            directory.Delete();
        }
    }
}
