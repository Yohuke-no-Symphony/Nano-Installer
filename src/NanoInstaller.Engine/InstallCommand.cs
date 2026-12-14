namespace NanoInstaller.Engine;

/// <summary>Validated installer command line, including the legacy NSIS conventions.</summary>
public sealed record InstallCommand
{
    public bool Silent { get; private set; }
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
                case "/desktopshortcut" when !uninstall:
                    result.DesktopShortcut = true;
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
            (result.Operation.HasValue && (!result.Silent || result.AllUsers != true)))
        {
            throw new ArgumentException("Invalid upgrade or elevation arguments.");
        }
        return result;
    }
}
