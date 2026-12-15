using System.Diagnostics;
using NanoInstaller.Core;
using NanoInstaller.Engine;
using NanoInstaller.Packaging;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Setup;

internal sealed class SetupWorkflow(string installer, PackageReader reader, InstallCommand command)
{
    private readonly WindowsInstallationPlatform platform = new(command.OnConflict);
    private InstallPlan Plan => reader.Plan;
    internal bool RestartRequired { get; private set; }
    internal bool IsUpgrade { get; private set; }

    internal InstallOptions Defaults()
    {
        using var process = command.WaitPid is { } pid ? Process.GetProcessById(pid) : null;
        var executable = process?.MainModule?.FileName;
        var id = Plan.Get("Id");
        var preferred = command.AllUsers ?? Plan.Get("Scope").Equals("AllUsers", StringComparison.OrdinalIgnoreCase);
        var scopes = command.AllUsers.HasValue ? new[] { preferred } : [preferred, !preferred];
        var existing = new List<InstallOptions>();
        foreach (var allUsers in scopes)
        {
            var pending = platform.Pending(id, allUsers);
            var registered = pending ?? platform.Find(id, allUsers);
            if (registered == null && Plan.Upgrade.TryGetValue("RegistryId", out var legacyId))
            {
                registered = platform.Find(legacyId, allUsers);
            }
            if (registered == null)
            {
                continue;
            }
            var directory = InstallPaths.Root(registered);
            if (command.Directory != null && !string.Equals(directory, InstallPaths.Root(command.Directory), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (process != null && !string.Equals(InstallPaths.Child(directory, Plan.Get("EntryPoint")), executable, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var record = InstallationState.Read(directory);
            if (record != null)
            {
                if (record.Id != id || record.AllUsers != allUsers)
                {
                    throw new InvalidDataException("Installation record and selected product do not match.");
                }
                existing.Add(record.Options);
                continue;
            }
            var legacy = pending == null ? LegacyInstallation.Detect(directory, allUsers) : null;
            if (legacy == null && pending == null)
            {
                throw new InvalidDataException("An installation was registered without a matching ownership record.");
            }
            existing.Add(new(directory, allUsers, legacy?.DesktopShortcut == true,
                Language: legacy?.Language switch { "2052" => "zh-CN", "1033" => "en-US", _ => null }));
        }
        if (command.Upgrade && existing.Count != 1)
        {
            throw new InvalidDataException("Upgrade requires one registered installation matching the caller's executable and scope.");
        }
        var options = existing.FirstOrDefault() ?? new(command.Directory ??
            WindowsAccess.DefaultDirectory(Plan.Get("DirectoryName", Plan.Get("Name")), preferred),
            preferred, bool.Parse(Plan.Get("DesktopShortcut", "false")), bool.Parse(Plan.Get("StartMenuShortcut", "true")));
        var defaults = command.ResolveOptions(Plan, options);
        if (process != null)
        {
            _ = process.SafeHandle;
            if (command.ReadyEvent is { } ready)
            {
                using var signal = EventWaitHandle.OpenExisting($@"Local\NanoInstaller.Ready.{ready:N}");
                signal.Set();
            }
            if (!process.WaitForExit(120000))
            {
                throw new IOException("The application is still running. Close it and retry.");
            }
        }
        IsUpgrade = existing.Count > 0;
        return defaults;
    }

    internal InstallRecord Install(InstallOptions options, IProgress<InstallProgress>? progress = null, CancellationToken token = default)
    {
        var elevate = options.AllUsers && !WindowsAccess.IsAdministrator;
        if (reader.Prerequisites.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            InstallationEngine.ValidateSelection(Plan, reader.Files, options);
            if (!elevate)
            {
                platform.Validate(InstallPaths.Root(options.Directory), options.AllUsers);
            }
            RestartRequired |= WindowsPrerequisites.Run(reader,
                id => ElevatedInstall.RunPrerequisite(installer, id, token), token,
                name => progress?.Report(new(0, "Prerequisite", name)));
            token.ThrowIfCancellationRequested();
        }
        if (elevate)
        {
            return ElevatedInstall.Run(installer, options, command.OnConflict, progress, token);
        }
        return new InstallationEngine(platform).Install(Plan, reader.Files, options, reader.ExtractPayload, progress, token);
    }

    internal void Launch(InstallRecord record, bool relaunch)
    {
        var action = relaunch ? null : record.ResolveLaunch(Plan);
        var entry = action?.Get("Target", Plan.Get("EntryPoint")) ?? Plan.Get("EntryPoint");
        if (record.Id != Plan.Get("Id") || !reader.Files.Any(file => file.Path.Equals(entry.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("The selected program does not belong to this package.");
        }
        var root = InstallPaths.Root(record.Directory);
        if (!string.Equals(platform.Find(record.Id, record.AllUsers), root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Unable to confirm installation location for launch.");
        }
        using var process = Process.Start(new ProcessStartInfo(InstallPaths.Child(root, entry))
        {
            UseShellExecute = false,
            WorkingDirectory = root,
            Arguments = action?.Get("Arguments") ?? ""
        });
    }
}
