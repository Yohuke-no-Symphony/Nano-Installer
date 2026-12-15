using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Engine;
using static NanoInstaller.Platform.Windows.WindowsRegistration;

namespace NanoInstaller.Platform.Windows;

/// <summary>Scopes Windows registration, shell links, environment changes and NSIS migration to the selected product.</summary>
public sealed class WindowsInstallationPlatform : IInstallationPlatform
{
    private const string OWNED_LINKS = "NanoShortcutHashes";
    private const string OWNED_PATHS = "NanoPathEntries";
    private const string PENDING = @"Software\NanoInstaller";
    private const string REGISTRY_BACKUP = "registry.json";
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    private readonly EnvironmentConflictPolicy onConflict;

    /// <summary>Uses the conservative, noninteractive policy when no installer choices are provided.</summary>
    public WindowsInstallationPlatform() : this(EnvironmentConflictPolicy.Keep)
    {
    }

    /// <summary>Sets the conflict policy for this invocation without changing the saved installation options.</summary>
    public WindowsInstallationPlatform(EnvironmentConflictPolicy onConflict)
    {
        if (!Enum.IsDefined(onConflict))
        {
            throw new ArgumentOutOfRangeException(nameof(onConflict));
        }
        this.onConflict = onConflict;
    }

    /// <inheritdoc />
    public string? Find(string productId, bool allUsers)
    {
        using var root = Open(allUsers);
        return Read(root, Key(productId), "InstallLocation").Value;
    }

    /// <summary>Locates an interrupted transaction even after a legacy uninstaller removed its registration.</summary>
    public string? Pending(string id, bool allUsers)
    {
        using var root = Open(allUsers);
        var marker = Read(root, PENDING, "Pending-" + id).Value;
        return marker is { Length: > 64 } ? marker[64..] : null;
    }

    internal static bool RegisteredOrPending(string productId, bool allUsers)
    {
        using var root = Open(allUsers);
        using var installed = root.OpenSubKey(Key(productId));
        return installed != null || Read(root, PENDING, "Pending-" + productId).Value != null;
    }

    internal static void VerifyInventory(InstallRecord record)
    {
        using var root = Open(record.AllUsers);
        if (Read(root, Key(record.Id), INVENTORY_HASH).Value != InventoryHash(record))
        {
            throw new InvalidDataException("Installation inventory does not match the recorded product.");
        }
    }

    /// <inheritdoc />
    public void Validate(string directory, bool allUsers) => WindowsAccess.Validate(directory, allUsers);

    /// <inheritdoc />
    public void Track(InstallChange change, bool active)
    {
        using var root = Open(change.AllUsers);
        Write(root, new(PENDING, "Pending-" + change.ProductId, active ? RecoveryMarker(change) : null));
    }

    /// <inheritdoc />
    public void ValidateRecovery(InstallChange change)
    {
        using var root = Open(change.AllUsers);
        if (Read(root, PENDING, "Pending-" + change.ProductId).Value != RecoveryMarker(change))
        {
            throw new InvalidDataException("The transaction journal does not match the registered recovery marker.");
        }
    }

    private static string RecoveryMarker(InstallChange change)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(change, EngineJson.Default.InstallChange));
        using var snapshot = File.OpenRead(InstallPaths.Child(change.Directory, InstallPaths.WORKSPACE + "/" + REGISTRY_BACKUP));
        hash.AppendData(SHA256.HashData(snapshot));
        return Convert.ToHexString(hash.GetHashAndReset()) + change.Directory;
    }

    /// <inheritdoc />
    public void Capture(InstallChange change, string workspace)
    {
        using var root = Open(change.AllUsers);
        var previous = Entries(change.Previous).ToArray();
        if (change.Previous != null && previous.Single(value => value.Name == INVENTORY_HASH && value.Path == Key(change.ProductId)).Value !=
            Read(root, Key(change.ProductId), INVENTORY_HASH).Value)
        {
            throw new InvalidDataException("Installation inventory does not match the recorded product.");
        }
        var values = new List<RegistryEntry>();
        foreach (var item in previous.Concat(Entries(change.Next)))
        {
            var existing = Read(root, item.Path, item.Name);
            if (existing.Value != null && !previous.Any(old => Matches(old, item)) &&
                !(change.Legacy && Comparer.Equals(item.Path, Key(change.LegacyId!))))
            {
                throw new IOException($"Refusing to overwrite an unowned registry value: {item.Path}\\{item.Name}");
            }
            values.Add(existing);
        }
        if (change.Legacy)
        {
            CheckLegacyLinks(change);
            var path = Key(change.LegacyId!);
            using var old = root.OpenSubKey(path) ?? throw new InvalidDataException("Missing legacy registration.");
            values.AddRange(old.GetValueNames().Select(name => Read(root, path, name)));
        }
        var pathOwnership = Read(root, Key(change.ProductId), OWNED_PATHS);
        values.Add(pathOwnership);
        values.Add(Read(root, Key(change.ProductId), OWNED_LINKS));
        if (HasPathChange(change))
        {
            var environmentPath = Read(root, EnvironmentKey(change.AllUsers), "Path");
            _ = PlanPathChange(change, environmentPath, pathOwnership);
            values.Add(environmentPath);
        }
        new WindowsFileAssociations(change).Capture(root, values);
        new WindowsEnvironmentVariables(change).Capture(root, values, onConflict);
        using (var output = File.Create(Path.Combine(workspace, REGISTRY_BACKUP)))
        {
            JsonSerializer.Serialize(output, values.ToArray(), RegistryJson.Default.RegistryEntryArray);
            output.Flush(true);
        }
        var previousLinks = Links(change.Previous).ToHashSet(Comparer);
        var index = 0;
        foreach (var link in AffectedLinks(change))
        {
            if (File.Exists(link))
            {
                if (!previousLinks.Contains(link) && !change.Legacy)
                {
                    throw new IOException($"Refusing to replace unowned shortcut: {link}");
                }
                File.Copy(link, Path.Combine(workspace, $"shortcut-{index}"));
            }
            index++;
        }
    }

    /// <inheritdoc />
    public void Migrate(InstallChange change)
    {
        using var root = Open(change.AllUsers);
        var path = Key(change.LegacyId!);
        var binary = InstallPaths.Child(change.Directory, InstallPaths.UNINSTALLER);
        var registered = Read(root, path, "UninstallString").Value;
        var scope = change.Next!.Options.Scope;
        if (!Comparer.Equals(registered, $"\"{binary}\" /{scope}") ||
            !Comparer.Equals(Find(change.LegacyId!, change.AllUsers), change.Directory))
        {
            throw new InvalidDataException("Inconsistent legacy uninstaller or product registration.");
        }
        if (change.AllUsers)
        {
            WindowsAccess.RequireProtected(new FileInfo(binary));
        }
        CheckLegacyLinks(change);
        var start = new ProcessStartInfo(binary)
        {
            UseShellExecute = false,
            WorkingDirectory = change.Directory,
            Arguments = $"/S /{scope} _?={change.Directory}"
        };
        using var process = Process.Start(start) ?? throw new IOException("Unable to start legacy uninstaller.");
        process.WaitForExit();
        if (process.ExitCode != 0 || Find(change.LegacyId!, change.AllUsers) != null)
        {
            throw new IOException("Legacy uninstall did not complete successfully.");
        }
        File.Delete(binary);
    }

    /// <inheritdoc />
    public void Apply(InstallChange change)
    {
        using var root = Open(change.AllUsers);
        var nextEntries = Entries(change.Next).ToArray();
        foreach (var previous in Entries(change.Previous))
        {
            if (!nextEntries.Any(item => Matches(previous, item)) && Read(root, previous.Path, previous.Name).Value == previous.Value)
            {
                Write(root, previous with { Value = null });
            }
        }
        foreach (var item in nextEntries)
        {
            Write(root, item);
        }
        var variables = new WindowsEnvironmentVariables(change);
        var hasPath = HasPathChange(change);
        if (hasPath || variables.Active)
        {
            ValidateRecovery(change);
            var backup = ReadBackup(InstallPaths.Child(change.Directory, InstallPaths.WORKSPACE));
            if (hasPath)
            {
                UpdatePath(root, change, backup);
            }
            if (variables.Active)
            {
                variables.Apply(root, backup.Single(item => item.VariableChanges != null));
            }
        }
        new WindowsFileAssociations(change).Apply(root);
        UpdateLinks(root, change);
    }

    private static void CheckLegacyLinks(InstallChange change)
    {
        var legacy = LegacyInstallation.Detect(change.Directory, change.AllUsers)
            ?? throw new InvalidDataException("Missing legacy installation state.");
        if (legacy.DesktopShortcut && !change.LegacyLinks.Any(item => Comparer.Equals(item.Get("Location"), "Desktop")))
        {
            throw new InvalidDataException("Legacy migration requires an explicit desktop shortcut definition.");
        }
        foreach (var item in change.LegacyLinks)
        {
            var link = Shortcut(item, change.AllUsers);
            if (!File.Exists(link) || !legacy.DesktopShortcut && Comparer.Equals(item.Get("Location"), "Desktop"))
            {
                continue;
            }
            var target = item.Get("Target", change.Next!.EntryPoint);
            var arguments = Comparer.Equals(target, InstallPaths.UNINSTALLER) ? "/" + change.Next.Options.Scope : item.Get("Arguments");
            if (!ShellShortcut.Matches(link, InstallPaths.Child(change.Directory, target), Interpolate(change.Next, arguments)))
            {
                throw new IOException($"The legacy shortcut was changed. Move it before migrating: {link}");
            }
        }
    }

    private static string Digest(string link)
    {
        using var stream = File.OpenRead(link);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static Dictionary<string, string> LinkHashes(RegistryKey root, InstallChange change)
    {
        var data = Read(root, Key(change.ProductId), OWNED_LINKS).Value;
        return data == null ? new(Comparer) : new(JsonSerializer.Deserialize(data, RegistryJson.Default.DictionaryStringString)
            ?? throw new InvalidDataException("Invalid shortcut inventory."), Comparer);
    }

    private static void UpdateLinks(RegistryKey root, InstallChange change)
    {
        var existing = LinkHashes(root, change);
        var created = new Dictionary<string, string>(Comparer);
        var key = Key(change.ProductId);
        void Record() => Write(root, new(key, OWNED_LINKS, created.Count == 0 ? null :
            JsonSerializer.Serialize(created, RegistryJson.Default.DictionaryStringString)));

        var previous = Links(change.Previous).ToHashSet(Comparer);
        foreach (var link in previous.Except(Links(change.Next), Comparer))
        {
            if (File.Exists(link) && existing.TryGetValue(link, out var hash) && Digest(link) == hash)
            {
                RemoveLink(link, change.AllUsers);
            }
        }
        if (change.Next is { } next)
        {
            foreach (var item in next.Shortcuts)
            {
                var target = InstallPaths.Child(next.Directory, item.Get("Target", next.EntryPoint));
                var link = Shortcut(item, next.AllUsers);
                var replace = File.Exists(link);
                if (replace && !previous.Contains(link))
                {
                    throw new IOException($"Refusing to overwrite an unowned shortcut: {link}");
                }
                if (replace && (!existing.TryGetValue(link, out var hash) || Digest(link) != hash))
                {
                    continue;
                }
                var temporary = Path.Combine(Path.GetDirectoryName(link)!, $"Nano-{Guid.NewGuid():N}.lnk");
                try
                {
                    var workingDirectory = item.Get("WorkingDirectory") switch
                    {
                        "" => Path.GetDirectoryName(target)!,
                        "." => next.Directory,
                        var relative => InstallPaths.Child(next.Directory, relative)
                    };
                    var icon = item.Values.TryGetValue("Icon", out var relativeIcon)
                        ? InstallPaths.Child(next.Directory, relativeIcon)
                        : item.Values.ContainsKey("IconIndex") ? target : null;
                    ShellShortcut.Save(temporary, target, Interpolate(next, item.Get("Arguments")),
                        workingDirectory, icon, FileAssociationRegistration.IconIndex(item));
                    created.Add(link, Digest(temporary));
                    Record();
                    File.Move(temporary, link, replace);
                }
                finally
                {
                    File.Delete(temporary);
                }
            }
        }
        Record();
    }

    /// <inheritdoc />
    public void Restore(InstallChange change, string workspace)
    {
        using var root = Open(change.AllUsers);
        var entries = ReadBackup(workspace);
        var written = LinkHashes(root, change);
        var associations = new WindowsFileAssociations(change);
        associations.Restore(root, entries);
        var restorePath = entries.Any(item => IsPath(item, change));
        if (restorePath)
        {
            RestorePath(root, change, entries);
        }
        foreach (var item in entries)
        {
            if (item.VariableChanges != null)
            {
                new WindowsEnvironmentVariables(change).Restore(root, item);
                continue;
            }
            if (restorePath && (IsPath(item, change) || IsPathOwnership(item, change)))
            {
                continue;
            }
            if (!associations.Contains(item))
            {
                Write(root, item, removeEmptyKey: !Comparer.Equals(item.Path, EnvironmentKey(change.AllUsers)));
            }
        }
        var index = 0;
        foreach (var link in AffectedLinks(change))
        {
            var file = InstallPaths.Child(workspace, $"shortcut-{index++}");
            if (File.Exists(link) && (!written.TryGetValue(link, out var hash) || Digest(link) != hash))
            {
                continue;
            }
            if (File.Exists(file))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(link)!);
                File.Copy(file, link, true);
            }
            else
            {
                RemoveLink(link, change.AllUsers);
            }
        }
    }

    private static bool Matches(RegistryEntry left, RegistryEntry right) =>
        Comparer.Equals(left.Path, right.Path) && Comparer.Equals(left.Name, right.Name);

    private static RegistryEntry[] ReadBackup(string workspace)
    {
        using var input = File.OpenRead(InstallPaths.Child(workspace, REGISTRY_BACKUP));
        return JsonSerializer.Deserialize(input, RegistryJson.Default.RegistryEntryArray)
            ?? throw new InvalidDataException("Invalid registration backup.");
    }

    private static bool IsPath(RegistryEntry item, InstallChange change) =>
        Comparer.Equals(item.Name, "Path") && Comparer.Equals(item.Path, EnvironmentKey(change.AllUsers));

    private static bool IsPathOwnership(RegistryEntry item, InstallChange change) =>
        Comparer.Equals(item.Name, OWNED_PATHS) && Comparer.Equals(item.Path, Key(change.ProductId));

    private static bool HasPathChange(InstallChange change) =>
        (change.Previous?.Actions ?? []).Concat(change.Next?.Actions ?? []).Any(item => Comparer.Equals(item.Get("Type"), "AddToPath"));

    private static IEnumerable<string> PathEntries(InstallRecord? record)
    {
        if (record == null)
        {
            yield break;
        }
        foreach (var action in record.Actions)
        {
            if (!Comparer.Equals(action.Get("Type"), "AddToPath"))
            {
                continue;
            }
            var target = action.Get("Target", ".");
            yield return target == "." ? record.Directory : InstallPaths.Child(record.Directory, target);
        }
    }

    private static EnvironmentPathChange PlanPathChange(InstallChange change, RegistryEntry path, RegistryEntry ownership)
    {
        if (path.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) || ownership.Kind != RegistryValueKind.String)
        {
            throw new InvalidDataException("Invalid PATH or PATH ownership registry value.");
        }
        return EnvironmentPathChange.Compute(path.Value, ownership.Value, PathEntries(change.Previous), PathEntries(change.Next));
    }

    private static void UpdatePath(RegistryKey root, InstallChange change, RegistryEntry[] entries)
    {
        var path = entries.Single(item => IsPath(item, change));
        var ownership = entries.Last(item => IsPathOwnership(item, change));
        var update = PlanPathChange(change, path, ownership);
        if (Read(root, ownership.Path, ownership.Name) != ownership || Read(root, path.Path, path.Name) != path)
        {
            throw new IOException("PATH changed during the installation. Retry with the updated environment.");
        }
        if (update.Ownership != ownership.Value)
        {
            Write(root, ownership with { Value = update.Ownership });
        }
        if (update.Value != path.Value)
        {
            var kind = path.Value == null ? RegistryValueKind.ExpandString : path.Kind;
            Write(root, path with { Value = update.Value, Kind = kind }, removeEmptyKey: false);
            WindowsAccess.BroadcastEnvironment();
        }
    }

    private static void RestorePath(RegistryKey root, InstallChange change, RegistryEntry[] entries)
    {
        var path = entries.Single(item => IsPath(item, change));
        var ownership = entries.LastOrDefault(item => IsPathOwnership(item, change));
        if (ownership == null)
        {
            return;
        }
        EnvironmentPathChange expected;
        RegistryEntry currentOwner;
        RegistryEntry currentPath;
        try
        {
            expected = PlanPathChange(change, path, ownership);
            currentOwner = Read(root, ownership.Path, ownership.Name);
            currentPath = Read(root, path.Path, path.Name);
        }
        catch (InvalidDataException)
        {
            return;
        }
        if (currentOwner.Kind != ownership.Kind || currentPath.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
        {
            return;
        }
        var undo = expected.Rollback(new(path.Value, ownership.Value), new(currentPath.Value, currentOwner.Value));
        if (undo.Value != currentPath.Value)
        {
            var kind = currentPath.Value == null ? path.Kind : currentPath.Kind;
            Write(root, currentPath with { Value = undo.Value, Kind = kind }, removeEmptyKey: false);
            WindowsAccess.BroadcastEnvironment();
        }
        if (undo.Ownership != currentOwner.Value)
        {
            Write(root, currentOwner with { Value = undo.Ownership });
        }
    }

    private static IEnumerable<string> AffectedLinks(InstallChange change) =>
        Links(change.Previous).Concat(Links(change.Next)).Concat(change.LegacyLinks.Select(item => Shortcut(item, change.AllUsers)))
            .Distinct(Comparer);

    private static IEnumerable<string> Links(InstallRecord? record) =>
        record == null ? [] : record.Shortcuts.Select(item => Shortcut(item, record.AllUsers));

    private static string Shortcut(PlanItem item, bool allUsers)
    {
        var desktop = Comparer.Equals(item.Get("Location"), "Desktop");
        var folder = desktop
            ? allUsers ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory
            : allUsers ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs;
        var parent = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
        return InstallPaths.Child(InstallPaths.Root(parent), InstallPaths.Relative(item.Get("Name")) + ".lnk");
    }

    private static void RemoveLink(string path, bool allUsers)
    {
        File.Delete(path);
        var programs = Environment.GetFolderPath(allUsers ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs);
        var folder = Path.GetDirectoryName(path)!;
        if (folder.StartsWith(programs + "\\", StringComparison.OrdinalIgnoreCase) && Directory.Exists(folder) &&
            !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }
}
