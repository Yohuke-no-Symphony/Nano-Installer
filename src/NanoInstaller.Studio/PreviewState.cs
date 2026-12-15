using NanoInstaller.Core;
using NanoInstaller.Engine;

namespace NanoInstaller.Studio;

internal sealed class PreviewState
{
    private readonly HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> shortcuts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> registry = new(StringComparer.OrdinalIgnoreCase);

    private readonly string[] prerequisites;

    internal PreviewState(InstallRecord record, IReadOnlyList<PlanItem> dependencies, CancellationToken token)
    {
        prerequisites = [.. dependencies.Select(item =>
            (item.Get("Name") is { Length: > 0 } name ? name : item.Id) + "  ·  " + item.Get("Source"))];
        var root = record.Directory.TrimEnd('\\', '/');
        var hive = record.AllUsers ? "HKLM" : "HKCU";
        string Child(string relative) => root + "\\" + InstallPaths.Relative(relative).Replace('/', '\\');
        string Expand(string text) => text.Replace("{app}", root, StringComparison.OrdinalIgnoreCase)
            .Replace("{scope}", record.Options.Scope, StringComparison.OrdinalIgnoreCase);
        directories.Add(root);
        foreach (var item in record.Directories)
        {
            token.ThrowIfCancellationRequested();
            directories.Add(Child(item));
        }
        files.Add(Child(InstallPaths.RECEIPT));
        foreach (var item in record.Files)
        {
            token.ThrowIfCancellationRequested();
            files.Add(Child(item));
        }
        foreach (var link in record.Shortcuts)
        {
            var desktop = link.Get("Location") == "Desktop";
            var folder = desktop ? record.AllUsers ? "CommonDesktop" : "Desktop" : record.AllUsers ? "CommonPrograms" : "Programs";
            var name = InstallPaths.Relative(link.Get("Name")).Replace('/', '\\');
            var target = Child(link.Get("Target", record.EntryPoint));
            shortcuts.Add($"{{{folder}}}\\{name}.lnk", (target + " " + Expand(link.Get("Arguments"))).TrimEnd());
        }
        var key = $@"{hive}\Software\Microsoft\Windows\CurrentVersion\Uninstall\{record.Id}\";
        registry[key + "DisplayName"] = record.Name;
        registry[key + "DisplayVersion"] = record.Version;
        registry[key + "Publisher"] = record.Publisher;
        registry[key + "InstallLocation"] = root;
        registry[key + "DisplayIcon"] = $"\"{Child(record.EntryPoint)}\",0";
        registry[key + "UninstallString"] = $"\"{Child(InstallPaths.UNINSTALLER)}\" /{record.Options.Scope}";
        registry[key + "QuietUninstallString"] = $"\"{Child(InstallPaths.UNINSTALLER)}\" /S /{record.Options.Scope}";
        registry[key + "NoModify"] = "1";
        registry[key + "NoRepair"] = "1";
        foreach (var item in record.Registry)
        {
            var path = InstallPaths.Relative(item.Get("Key")).Replace('/', '\\');
            registry.Add($"{hive}\\{path}\\{item.Get("Name")}", Expand(item.Get("Value")));
        }
        foreach (var (path, name, value) in FileAssociationRegistration.Entries(record))
        {
            registry.Add($"{hive}\\{path}\\{name}", value);
        }
        var additions = record.Actions.Where(action => action.Get("Type") == "AddToPath")
            .Select(action => action.Get("Target", ".") is var target && target != "." ? Child(target) : root)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var environment = record.AllUsers ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment" : "Environment";
        foreach (var item in record.Actions.Where(action => action.Get("Type") == "SetVariable"))
        {
            var value = EnvironmentVariableRules.Expand(item.Get("Value"), root, record.Options.Scope);
            registry.Add($"{hive}\\{environment}\\{item.Get("Name")}", value);
        }
        if (additions.Length > 0)
        {
            registry[$"{hive}\\{environment}\\Path"] = "%PATH%;" + string.Join(';', additions);
        }
    }

    internal int FileCount => files.Count;

    private static string Summary(StudioLabels labels, bool scanned, int count)
    {
        var source = labels.Get(scanned ? "Preview.Scanned" : "Preview.Declared");
        return $"{labels.Preview}  ·  {source}  ·  {labels.FormatText("Preview.FileCount", count)}";
    }

    internal IEnumerable<StudioOutputLine> Describe(bool scanned)
    {
        var count = FileCount;
        yield return new("", Message: labels => Summary(labels, scanned, count));
        foreach (var prerequisite in prerequisites)
        {
            yield return new(prerequisite, "Group.Prerequisites");
        }
        foreach (var (key, value) in shortcuts)
        {
            yield return new($"{key}  →  {value}", "Preview.Shortcut");
        }
        foreach (var (key, value) in registry)
        {
            yield return new($"{key} = {value}", "Group.Registry");
        }
        foreach (var path in directories)
        {
            yield return new(path, "Preview.Directory");
        }
        foreach (var path in files)
        {
            yield return new(path, "Preview.File");
        }
    }
}
