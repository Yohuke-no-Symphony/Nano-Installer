using NanoInstaller.Core;

namespace NanoInstaller.Engine;

/// <summary>Immutable ownership inventory used for updates and removal.</summary>
public sealed record InstallRecord(
    string Id,
    string Name,
    string Publisher,
    string Version,
    string FileVersion,
    string EntryPoint,
    InstallOptions Options,
    string[] Files,
    string[] Directories,
    PlanItem[] Shortcuts,
    PlanItem[] Registry,
    PlanItem[] Actions,
    long Size)
{
    public string[] OwnedDirectories { get; init; } = [];
    public Dictionary<string, string> CleanupText { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public PlanItem[] UninstallActions { get; init; } = [];
    public string Directory => Options.Directory;
    public bool AllUsers => Options.AllUsers;

    /// <summary>Finds the first selected launch action, taking its executable and arguments from the package.</summary>
    public PlanItem? ResolveLaunch(InstallPlan plan)
    {
        static bool IsLaunch(PlanItem item) => item.Get("Type").Equals("Launch", StringComparison.OrdinalIgnoreCase);
        var selected = Actions.Where(IsLaunch).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        return plan.Actions.FirstOrDefault(item => IsLaunch(item) && selected.Contains(item.Id));
    }
}
