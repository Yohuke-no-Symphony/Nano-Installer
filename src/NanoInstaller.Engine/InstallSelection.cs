using NanoInstaller.Core;

namespace NanoInstaller.Engine;

internal static class InstallSelection
{
    internal static InstallRecord Resolve(InstallPlan plan, IReadOnlyList<PackageFile> files, InstallOptions options)
    {
        var language = plan.ResolveLanguage(options.Language);
        var state = new RuntimeState(new(plan), new(options.Directory, options.AllUsers, options.DesktopShortcut,
            options.StartMenuShortcut, options.LaunchApplication, language, options.Components, options.Tasks, options.Variables));
        options = options with { Components = state.Components, Tasks = state.Tasks, Language = language };
        bool Include(string component, string condition) =>
            (component.Length == 0 || bool.Parse(state.Get("Component." + component))) && state.Matches(condition);
        bool Included(PlanItem item) => Include(item.Get("Component"), item.Get("Condition"));

        var selectedFiles = files.Where(file => Include(file.Component, file.Condition)).ToArray();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in selectedFiles)
        {
            var path = InstallPaths.Relative(file.Path);
            if (InstallPaths.IsReserved(path) || !paths.Add(path))
            {
                throw new InvalidDataException($"Reserved or duplicate file '{path}'.");
            }
        }
        var entry = InstallPaths.Relative(plan.Get("EntryPoint"));
        if (!paths.Contains(entry) || !paths.Contains(InstallPaths.UNINSTALLER))
        {
            throw new InvalidDataException("Required executable or uninstaller is not selected.");
        }
        foreach (var item in plan.Directories.Where(Included))
        {
            directories.Add(InstallPaths.Relative(item.Get("Path")));
        }
        foreach (var relative in paths.Concat(directories).ToArray())
        {
            var path = relative;
            while (path.LastIndexOf('/') is var index && index > 0)
            {
                path = path[..index];
                directories.Add(path);
            }
        }
        if (directories.Any(path => InstallPaths.IsReserved(path) || paths.Contains(path)))
        {
            throw new InvalidDataException("Invalid directory selection.");
        }
        var links = plan.Shortcuts.Count > 0 ? plan.Shortcuts : Defaults(plan, entry);
        var selectedLinks = links.Where(Included)
            .Where(item => item.Get("Location").Equals("Desktop", StringComparison.OrdinalIgnoreCase)
                ? options.DesktopShortcut : options.StartMenuShortcut).ToArray();
        var actions = plan.Actions.Where(Included)
            .Concat(plan.FileAssociations.Where(Included).Select(FileAssociationRegistration.FileAction))
            .Concat(plan.UrlProtocols.Where(Included).Select(FileAssociationRegistration.ProtocolAction)).ToArray();
        var variableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in selectedLinks.Concat(actions))
        {
            if (EnvironmentVariableChange.IsVariable(item))
            {
                EnvironmentVariableChange.Validate(item, options, variableNames);
                continue;
            }
            if (item.Get("Type").Equals("AddToPath", StringComparison.OrdinalIgnoreCase))
            {
                var target = item.Get("Target", ".");
                if (target != "." && !directories.Contains(InstallPaths.Relative(target)))
                {
                    throw new InvalidDataException($"PATH target '{target}' is not selected.");
                }
            }
            else if (!paths.Contains(InstallPaths.Relative(item.Get("Target", entry))))
            {
                throw new InvalidDataException($"Target of '{item.Id}' is not selected.");
            }
            var working = item.Get("WorkingDirectory", ".");
            if (working != "." && !directories.Contains(InstallPaths.Relative(working)))
            {
                throw new InvalidDataException($"Working directory of '{item.Id}' is not selected.");
            }
            if (item.Values.TryGetValue("Icon", out var icon) &&
                (!paths.Contains(InstallPaths.Relative(icon)) ||
                    Path.GetExtension(icon).ToUpperInvariant() is not (".ICO" or ".EXE" or ".DLL")))
            {
                throw new InvalidDataException($"Invalid or unselected icon for '{item.Id}'.");
            }
            if (item.Values.ContainsKey("IconIndex"))
            {
                _ = FileAssociationRegistration.IconIndex(item);
            }
        }
        var result = new InstallRecord(plan.Get("Id"), plan.Get("Name"), plan.Get("Publisher"), plan.Get("Version"), plan.Get("FileVersion"),
            entry, options, [.. paths], [.. directories], selectedLinks, [.. plan.Registry.Where(Included)],
            actions, selectedFiles.Sum(file => file.Size))
        {
            CleanupText = plan.Uninstall.Where(pair => pair.Key.Equals("CleanupText", StringComparison.OrdinalIgnoreCase)
                || pair.Key.StartsWith("CleanupText.", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase),
            UninstallActions = [.. plan.UninstallActions.Where(item => state.AllowsCleanup(item.Get("Condition")))]
        };
        FileAssociationRegistration.Validate(result);
        return result;
    }

    private static List<PlanItem> Defaults(InstallPlan plan, string entry)
    {
        var name = plan.Get("Name");
        List<PlanItem> result =
        [
            new("Desktop", new() { ["Location"] = "Desktop", ["Name"] = name, ["Target"] = entry }),
            new("Start", new() { ["Location"] = "StartMenu", ["Name"] = $"{name}/{name}", ["Target"] = entry })
        ];
        if (bool.Parse(plan.Uninstall.GetValueOrDefault("CreateShortcut", "true")))
        {
            result.Add(new("Uninstall", new()
            {
                ["Location"] = "StartMenu",
                ["Name"] = $"{name}/{plan.Uninstall.GetValueOrDefault("Name", "Uninstall")}",
                ["Target"] = InstallPaths.UNINSTALLER
            }));
        }
        return result;
    }
}
