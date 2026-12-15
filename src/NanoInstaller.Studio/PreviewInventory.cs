using NanoInstaller.Core;
using NanoInstaller.Engine;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

internal sealed record PreviewInventory(PackageFile[] Files, List<PlanItem> Directories)
{
    internal static PreviewInventory FromDeclarations(InstallPlan plan, CancellationToken token)
    {
        var files = new Dictionary<string, PackageFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in plan.Files)
        {
            token.ThrowIfCancellationRequested();
            var target = group.Get("Target", ".");
            var prefix = target == "." ? "" : target + "/";
            foreach (var pattern in group.Get("Required").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (pattern.IndexOfAny(['*', '?']) >= 0)
                {
                    continue;
                }
                var path = WindowsPath.Relative(prefix + pattern);
                files.TryAdd(path, new(path, 0, "", group.Get("Component"), group.Get("Condition")));
            }
        }
        var entry = WindowsPath.Relative(plan.Get("EntryPoint"));
        files.TryAdd(entry, new(entry, 0, ""));
        return new([.. files.Values], plan.Directories);
    }

    internal PreviewState Simulate(InstallPlan plan, WizardOptions choices, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var options = new InstallOptions(choices.Directory, choices.AllUsers, choices.DesktopShortcut, choices.StartMenuShortcut,
            choices.Components?.ToArray(), choices.Tasks?.ToArray(), choices.Variables is null ? null : new(choices.Variables),
            choices.Language, choices.LaunchApplication);
        var selected = InstallSelection.Resolve(plan with { Directories = Directories },
            [.. Files, new(InstallPaths.UNINSTALLER, 0, "")], options);
        return new(selected, plan.Prerequisites, token);
    }
}
