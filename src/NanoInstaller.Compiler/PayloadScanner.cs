using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal sealed class PayloadScanner(ScriptDocument script, InstallPlan plan, string baseDirectory)
{
    private readonly Dictionary<string, string> directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PayloadSource> payload = [];
    private readonly List<PayloadSource> resources = [];

    internal BuildInput Build(bool scan)
    {
        foreach (var directory in plan.Directories)
        {
            Register(directory.Get("Path"), true, "Directories." + directory.Id, "Path");
        }
        foreach (var item in plan.Files)
        {
            var patterns = new PayloadPatterns(script, item);
            if (scan)
            {
                Scan(item, patterns);
            }
        }
        var icon = plan.Get("Icon");
        if (scan)
        {
            ValidateTargets();
            if (icon.Length > 0)
            {
                icon = ResourcePath("Setup", "Icon", icon, [".ico"]);
            }
            CollectImages();
            plan.Setup.Remove("Icon");
            plan.Files.Clear();
        }
        payload.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.TargetPath, right.TargetPath));
        return new(plan, payload, icon.Length == 0 ? null : icon) { Resources = resources };
    }

    private void Scan(PlanItem item, PayloadPatterns patterns)
    {
        var section = "Files." + item.Id;
        var target = item.Get("Target", ".").Replace('\\', '/');
        var prefix = target == "." ? "" : target + "/";
        var preserve = bool.Parse(item.Get("KeepEmptyDirectories", "false"));
        var start = payload.Count;
        try
        {
            var source = Resolve(item.Get("Source"));
            if (File.Exists(source))
            {
                AddFile(source, Path.GetFileName(source));
            }
            else
            {
                Stack<string> pending = new();
                pending.Push(source);
                while (pending.TryPop(out var folder))
                {
                    var empty = true;
                    foreach (var child in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal))
                    {
                        empty = false;
                        var attributes = File.GetAttributes(child);
                        RejectLink(child, attributes);
                        if (Path.DirectorySeparatorChar != '\\' && Path.GetFileName(child).Contains('\\'))
                        {
                            throw DiagnosticMessage.InvalidData("Diagnostic.AmbiguousPath", "Ambiguous Windows path '{0}'.", child);
                        }
                        if (attributes.HasFlag(FileAttributes.Directory))
                        {
                            pending.Push(child);
                        }
                        else
                        {
                            AddFile(child, Path.GetRelativePath(source, child).Replace('\\', '/'));
                        }
                    }
                    if (empty && preserve && folder != source)
                    {
                        var relative = Path.GetRelativePath(source, folder).Replace('\\', '/');
                        if (patterns.Excluded(relative) || patterns.Excluded(relative + "/"))
                        {
                            continue;
                        }
                        var path = Register(prefix + relative, true, section, "Source");
                        plan.Directories.Add(new($"{item.Id}.{plan.Directories.Count}", new(StringComparer.OrdinalIgnoreCase)
                        {
                            ["Path"] = path, ["Component"] = item.Get("Component"), ["Condition"] = item.Get("Condition")
                        }));
                    }
                }
            }
            patterns.Complete();
            if (payload.Count == start)
            {
                throw script.Error(section, "Source", new("Diagnostic.NoFiles", "The source did not produce any files."), "NS303");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            throw script.WrapError(section, "Source", "NS304", error);
        }

        void AddFile(string path, string relative)
        {
            if (patterns.Accept(relative))
            {
                var destination = Register(prefix + relative, false, section, "Target");
                payload.Add(new(path, destination, item.Get("Component"), item.Get("Condition")));
            }
        }
    }

    private string Register(string value, bool directory, string section, string key)
    {
        string relative;
        try
        {
            relative = WindowsPath.Relative(value);
        }
        catch (InvalidDataException error)
        {
            throw script.WrapError(section, key, "NS305", error);
        }
        if (relative.Split('/')[0].ToUpperInvariant() is "UNINSTALL.EXE" or "INSTALL-STATE.INI" or ".NANO-INSTALL.JSON" or ".NANO-TRANSACTION")
        {
            throw script.Error(section, key, new("Diagnostic.ReservedPath", "Reserved installer path '{0}'.", relative), "NS306");
        }
        if (!directory && (directories.ContainsKey(relative) || !files.Add(relative)))
        {
            throw script.Error(section, key, new("Diagnostic.DuplicateTarget", "Duplicate destination '{0}'.", relative), "NS307");
        }
        var end = directory ? relative.Length : relative.LastIndexOf('/');
        while (end > 0)
        {
            var path = relative[..end];
            if (files.Contains(path) || directories.TryGetValue(path, out var previous) && previous != path)
            {
                throw script.Error(section, key, new("Diagnostic.TargetConflict", "Conflicting destination '{0}'.", path), "NS308");
            }
            directories[path] = path;
            end = path.LastIndexOf('/');
        }
        return relative;
    }

    private void ValidateTargets()
    {
        if (!files.Contains(WindowsPath.Relative(plan.Get("EntryPoint"))))
        {
            throw script.Error("Setup", "EntryPoint",
                new("Diagnostic.MissingEntryPoint", "The entry point is not in the payload."), "NS309");
        }
        foreach (var item in plan.Shortcuts)
        {
            var target = WindowsPath.Relative(item.Get("Target", plan.Get("EntryPoint")));
            if (!files.Contains(target) && !target.Equals("Uninstall.exe", StringComparison.OrdinalIgnoreCase))
            {
                throw script.Error("Shortcuts." + item.Id, "Target",
                    new("Diagnostic.ShortcutTarget", "Unknown shortcut target '{0}'.", target), "NS310");
            }
        }
        foreach (var item in plan.Actions)
        {
            var path = item.Get("Type") == "AddToPath";
            var target = item.Get("Target", path ? "." : plan.Get("EntryPoint"));
            if (path ? target != "." && !directories.ContainsKey(WindowsPath.Relative(target)) : !files.Contains(WindowsPath.Relative(target)))
            {
                throw script.Error("Actions." + item.Id, "Target",
                    new("Diagnostic.ActionTarget", "Unknown action target '{0}'.", target), "NS311");
            }
        }
    }

    internal List<PayloadSource> CollectImages()
    {
        AddImage("Window", "Icon", plan.Window);
        AddImage("Theme", "Logo", plan.Theme);
        AddImage("Theme", "Banner", plan.Theme);
        foreach (var control in plan.Controls)
        {
            if (control.Get("Type") == "Image")
            {
                AddImage("Controls." + control.Id, "Source", control.Values);
            }
        }
        return resources;
    }

    private void AddImage(string section, string key, Dictionary<string, string> fields)
    {
        if (!fields.TryGetValue(key, out var value) || value.Length == 0)
        {
            return;
        }
        var file = ResourcePath(section, key, value, [".png", ".jpg", ".jpeg", ".webp", ".bmp"]);
        var resource = resources.Find(item => item.SourcePath == file);
        if (resource is null)
        {
            resource = new(file, $"branding/{resources.Count:D4}{Path.GetExtension(file).ToLowerInvariant()}");
            resources.Add(resource);
        }
        fields[key] = resource.TargetPath;
    }

    private string ResourcePath(string section, string key, string value, string[] extensions)
    {
        try
        {
            var path = Resolve(value);
            if (!extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) || !File.Exists(path) || new FileInfo(path).Length == 0)
            {
                throw script.Error(section, key,
                    new("Diagnostic.NonemptyResource", "Expected a non-empty file ({0}).", string.Join(", ", extensions)), "NS312");
            }
            return path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            throw script.WrapError(section, key, "NS313", error);
        }
    }

    private string Resolve(string source)
    {
        var path = Path.GetFullPath(source.Replace('\\', Path.DirectorySeparatorChar), baseDirectory);
        if (OperatingSystem.IsMacOS() && (path.StartsWith("/var/", StringComparison.Ordinal) || path.StartsWith("/tmp/", StringComparison.Ordinal)))
        {
            var alias = path[..4];
            if (Directory.ResolveLinkTarget(alias, true)?.FullName == "/private" + alias)
            {
                path = "/private" + path;
            }
        }
        var current = path;
        while (!string.IsNullOrEmpty(current) && current != baseDirectory)
        {
            RejectLink(current, File.GetAttributes(current));
            current = Path.GetDirectoryName(current);
        }
        RejectLink(path, File.GetAttributes(path));
        return path;
    }

    private static void RejectLink(string file, FileAttributes attributes)
    {
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.ReparsePoint", "Reparse points are not allowed: {0}", file);
        }
    }
}
