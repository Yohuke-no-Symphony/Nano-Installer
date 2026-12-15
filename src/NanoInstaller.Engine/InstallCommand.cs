using NanoInstaller.Core;

namespace NanoInstaller.Engine;

/// <summary>Validated installer command line, including the legacy NSIS conventions.</summary>
public sealed record InstallCommand
{
    private readonly Dictionary<string, bool> taskOverrides = new(StringComparer.OrdinalIgnoreCase);
    private EnvironmentConflictPolicy? conflictPolicy;

    public bool Silent { get; private set; }
    public EnvironmentConflictPolicy OnConflict => conflictPolicy ??
        (Silent || Upgrade ? EnvironmentConflictPolicy.Keep : EnvironmentConflictPolicy.Ask);
    public bool? AllUsers { get; private set; }
    public bool? DesktopShortcut { get; private set; }
    public string? Directory { get; private set; }
    public bool Upgrade { get; private set; }
    public int? WaitPid { get; private set; }
    public bool Relaunch { get; private set; }
    public Guid? ReadyEvent { get; private set; }
    public Guid? Operation { get; private set; }

    /// <summary>Reads switches and consumes a final unquoted directory argument verbatim.</summary>
    public static InstallCommand Parse(string[] args, bool uninstall = false)
    {
        var result = new InstallCommand();
        var directoryPrefix = uninstall ? "_?=" : "/D=";
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (argument.StartsWith(directoryPrefix, StringComparison.OrdinalIgnoreCase))
            {
                result.Directory = string.Join(' ', args[index..])[directoryPrefix.Length..];
                ArgumentException.ThrowIfNullOrWhiteSpace(result.Directory);
                break;
            }
            switch (argument.ToLowerInvariant())
            {
                case "/s":
                    result.Silent = true;
                    break;
                case "/currentuser" or "/allusers" when result.AllUsers is null:
                    result.AllUsers = argument.Equals("/AllUsers", StringComparison.OrdinalIgnoreCase);
                    break;
                case "/desktopshortcut" or "/nodesktopshortcut" when !uninstall && result.DesktopShortcut is null:
                    result.DesktopShortcut = argument.Equals("/DesktopShortcut", StringComparison.OrdinalIgnoreCase);
                    break;
                case "/addtopath" or "/noaddtopath" when !uninstall:
                    result.SetTask("AddToPath", argument.Equals("/AddToPath", StringComparison.OrdinalIgnoreCase));
                    break;
                case var option when !uninstall && option.StartsWith("/task=", StringComparison.Ordinal):
                    result.SetTask(argument["/Task=".Length..], true);
                    break;
                case var option when !uninstall && option.StartsWith("/notask=", StringComparison.Ordinal):
                    result.SetTask(argument["/NoTask=".Length..], false);
                    break;
                case var option when !uninstall && result.conflictPolicy == null &&
                    option.StartsWith("/onconflict=", StringComparison.Ordinal):
                    result.conflictPolicy = option["/onconflict=".Length..] switch
                    {
                        "keep" => EnvironmentConflictPolicy.Keep,
                        "overwrite" => EnvironmentConflictPolicy.Overwrite,
                        "fail" => EnvironmentConflictPolicy.Fail,
                        _ => throw new ArgumentException("Expected /OnConflict=Keep, Overwrite or Fail.")
                    };
                    break;
                case "--upgrade" when !uninstall:
                    result.Upgrade = true;
                    break;
                case "--wait-pid" when !uninstall && result.WaitPid is null && ++index < args.Length
                    && int.TryParse(args[index], out var pid) && pid > 0:
                    result.WaitPid = pid;
                    break;
                case "--ready-event" when !uninstall && result.ReadyEvent is null && ++index < args.Length
                    && Guid.TryParseExact(args[index], "N", out var ready) && ready != Guid.Empty:
                    result.ReadyEvent = ready;
                    break;
                case "--relaunch" when !uninstall:
                    result.Relaunch = true;
                    break;
                case "--operation" when !uninstall && ++index < args.Length && Guid.TryParseExact(args[index], "N", out var id):
                    result.Operation = id;
                    break;
                default:
                    throw new ArgumentException($"Unsupported installation argument '{argument}'.");
            }
        }
        if (result.ReadyEvent.HasValue && !result.WaitPid.HasValue ||
            (!result.Upgrade && (result.WaitPid.HasValue || result.Relaunch)) ||
            (result.Upgrade && (result.Directory != null || result.Operation.HasValue)) ||
            (result.Operation.HasValue && (!result.Silent || result.AllUsers != true ||
                result.DesktopShortcut.HasValue || result.taskOverrides.Count > 0 || result.conflictPolicy.HasValue)))
        {
            throw new ArgumentException("Invalid upgrade or elevation arguments.");
        }
        return result;
    }

    private void SetTask(string id, bool enabled)
    {
        if (id.Length == 0 || id.StartsWith('.') || id.EndsWith('.') || id.Contains("..", StringComparison.Ordinal) ||
            id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) || !taskOverrides.TryAdd(id, enabled))
        {
            throw new ArgumentException($"Invalid or duplicate task selection '{id}'.");
        }
    }

    /// <summary>Applies explicit choices to project or saved defaults before the wizard evaluates conditions.</summary>
    public InstallOptions ResolveOptions(InstallPlan plan, InstallOptions defaults)
    {
        return defaults with
        {
            Language = plan.ResolveLanguage(defaults.Language),
            DesktopShortcut = DesktopShortcut ?? defaults.DesktopShortcut,
            LaunchApplication = Relaunch || !Silent && !Upgrade && bool.Parse(plan.Get("LaunchApplication", "true")),
            Tasks = taskOverrides.Count == 0 ? defaults.Tasks : ResolveTasks(plan, defaults.Tasks)
        };
    }

    private string[] ResolveTasks(InstallPlan plan, string[]? saved)
    {
        var choices = plan.Tasks.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, enabled) in taskOverrides)
        {
            if (!choices.TryGetValue(id, out var item))
            {
                throw new ArgumentException($"Unknown installation task '{id}'.");
            }
            if (!enabled && bool.Parse(item.Get("Required", "false")))
            {
                throw new ArgumentException($"Required installation task '{id}' cannot be disabled.");
            }
        }
        var previous = saved?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return plan.Tasks.Where(item => bool.Parse(item.Get("Required", "false")) ||
            taskOverrides.GetValueOrDefault(item.Id, previous?.Contains(item.Id) ?? bool.Parse(item.Get("Selected", "false"))))
            .Select(item => item.Id).ToArray();
    }
}
