using System.Globalization;
using NanoInstaller.Core;

namespace NanoInstaller.Engine;

internal static class InstallSelection
{
    internal static InstallRecord Resolve(InstallPlan plan, IReadOnlyList<PackageFile> files, InstallOptions options)
    {
        var values = new Dictionary<string, string>(plan.Variables, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in options.Variables ?? [])
        {
            if (values.ContainsKey(key))
            {
                values[key] = value;
            }
        }
        values["Scope"] = options.Scope;
        values["Directory"] = options.Directory;
        values["Language"] = options.Language ?? CultureInfo.CurrentUICulture.Name;
        values["Task.DesktopShortcut"] = options.DesktopShortcut.ToString();
        values["Task.StartMenuShortcut"] = options.StartMenuShortcut.ToString();
        values["LaunchApplication"] = options.LaunchApplication.ToString();

        void SetChoices(List<PlanItem> choices, string prefix, string[]? selected)
        {
            foreach (var item in choices)
            {
                var enabled = item.Get("Required").Equals("true", StringComparison.OrdinalIgnoreCase)
                    || (selected?.Contains(item.Id, StringComparer.OrdinalIgnoreCase)
                        ?? item.Get("Selected").Equals("true", StringComparison.OrdinalIgnoreCase));
                values[prefix + item.Id] = enabled.ToString();
            }
        }

        SetChoices(plan.Components, "Component.", options.Components);
        SetChoices(plan.Tasks, "Task.", options.Tasks);

        string[] Active(List<PlanItem> choices, string prefix)
        {
            var active = new List<string>();
            foreach (var item in choices)
            {
                var key = prefix + item.Id;
                if (bool.Parse(values[key]) && ConditionEvaluator.Evaluate(item.Get("Condition"), values))
                {
                    active.Add(item.Id);
                }
                else
                {
                    values[key] = "False";
                }
            }
            return [.. active];
        }

        options = options with { Components = Active(plan.Components, "Component."), Tasks = Active(plan.Tasks, "Task.") };
        bool Include(string component, string condition) =>
            (component.Length == 0 || bool.Parse(values["Component." + component])) && ConditionEvaluator.Evaluate(condition, values);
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
        var actions = plan.Actions.Where(Included).ToArray();
        foreach (var item in selectedLinks.Concat(actions))
        {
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
        }
        return new(plan.Get("Id"), plan.Get("Name"), plan.Get("Publisher"), plan.Get("Version"), plan.Get("FileVersion"),
            entry, options, [.. paths], [.. directories], selectedLinks, [.. plan.Registry.Where(Included)],
            actions, selectedFiles.Sum(file => file.Size));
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
