using NanoInstaller.Engine;

namespace NanoInstaller.Studio;

internal sealed class PreviewState
{
    private readonly HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> shortcuts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> registry = new(StringComparer.OrdinalIgnoreCase);

    internal PreviewState(InstallRecord record, CancellationToken token)
    {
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
        var additions = record.Actions.Where(action => action.Get("Type") == "AddToPath")
            .Select(action => action.Get("Target", ".") is var target && target != "." ? Child(target) : root)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (additions.Length > 0)
        {
            var environment = record.AllUsers ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment" : "Environment";
            registry[$"{hive}\\{environment}\\Path"] = "%PATH%;" + string.Join(';', additions);
        }
    }

    internal IEnumerable<string> Describe(StudioLabels labels, bool scanned)
    {
        var source = scanned ? labels.Pick("Scanned files", "已扫描清单", "検証済みファイル")
            : labels.Pick("Declared files only", "仅模拟声明的文件", "宣言されたファイルのみ");
        yield return $"{labels.Preview}  ·  {source}  ·  {files.Count:N0} {labels.Files}";
        foreach (var (key, value) in shortcuts)
        {
            yield return $"[LNK]  {key}  →  {value}";
        }
        foreach (var (key, value) in registry)
        {
            yield return $"[REG]  {key} = {value}";
        }
        foreach (var path in directories)
        {
            yield return $"[DIR]  {path}";
        }
        foreach (var path in files)
        {
            yield return $"[FILE]  {path}";
        }
    }
}
