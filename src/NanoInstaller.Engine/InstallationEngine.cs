using System.Security.Cryptography;
using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Engine;

/// <summary>Serializes changes per product and coordinates durable file and system rollback.</summary>
public sealed class InstallationEngine(IInstallationPlatform platform)
{
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>Checks selected files and integration targets before running external prerequisites.</summary>
    public static void ValidateSelection(InstallPlan plan, IReadOnlyList<PackageFile> files, InstallOptions options)
    {
        var root = InstallPaths.Root(options.Directory);
        InstallSelection.Resolve(plan, files, options with { Directory = root });
    }

    /// <summary>Stages and verifies the entire package before replacing owned files.</summary>
    public InstallRecord Install(InstallPlan plan, IReadOnlyList<PackageFile> files, InstallOptions options, ExtractFiles extract,
        IProgress<InstallProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var root = InstallPaths.Root(options.Directory);
        var next = InstallSelection.Resolve(plan, files, options with { Directory = root });
        using var lease = Lock(next.Id);
        platform.Validate(root, next.AllUsers);
        Recover(root, next.Id, next.AllUsers);
        var previous = InstallationState.Read(root);
        var legacy = LegacyInstallation.Detect(root, next.AllUsers);
        var legacyId = plan.Upgrade.GetValueOrDefault("RegistryId", next.Id);
        var registered = platform.Find(legacy == null ? next.Id : legacyId, next.AllUsers);
        if (previous != null)
        {
            InstallationState.Verify(previous, root, next.Id, next.AllUsers);
            if (!bool.Parse(plan.Upgrade.GetValueOrDefault("AllowDowngrade", "false")) &&
                Version.TryParse(previous.FileVersion, out var oldVersion) && Version.TryParse(next.FileVersion, out var newVersion) &&
                newVersion < oldVersion)
            {
                throw new InvalidDataException("A newer build is already installed.");
            }
        }
        if (legacy != null && (!string.Equals(plan.Upgrade.GetValueOrDefault("Legacy"), "NSIS", StringComparison.OrdinalIgnoreCase)
                || previous != null || !File.Exists(InstallPaths.Child(root, next.EntryPoint))))
        {
            throw new InvalidDataException("Legacy installation cannot be matched to this product.");
        }
        if (registered != null && !Comparer.Equals(InstallPaths.Root(registered), root) ||
            registered == null && (previous != null || legacy != null) ||
            registered != null && previous == null && legacy == null ||
            Comparer.Equals(platform.Find(next.Id, !next.AllUsers), root))
        {
            throw new InvalidDataException("Registered installation and requested scope or directory do not match.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        var change = Prepare(root, previous, next, legacy != null, files.Sum(file => file.Size), cancellationToken)
            with { LegacyId = legacy != null ? legacyId : null, LegacyLinks = legacy != null ? [.. plan.Shortcuts] : [] };
        next = next with
        {
            OwnedDirectories = [.. (previous?.OwnedDirectories ?? []).Concat(change.CreatedDirectories).Intersect(next.Directories, Comparer)]
        };
        change = change with { Next = next };
        Execute(change, (stage, token) =>
        {
            extract(stage, new ExtractionProgress(progress, files.Sum(file => file.Size)), token);
            foreach (var file in next.Files)
            {
                if (!File.Exists(InstallPaths.Child(stage, file)))
                {
                    throw new InvalidDataException($"Missing staged file '{file}'.");
                }
            }
            InstallationState.Write(Path.Combine(stage, InstallPaths.RECEIPT), next, EngineJson.Default.InstallRecord);
        }, progress, cancellationToken);
        return next;
    }

    /// <summary>Removes only files and system entries owned by the selected product.</summary>
    public void Uninstall(string directory, bool allUsers, CancellationToken cancellationToken = default)
    {
        var root = InstallPaths.Root(directory);
        platform.Validate(root, allUsers);
        var id = InstallationState.Read(root)?.Id ?? ReadChange(root)?.ProductId
            ?? throw new InvalidDataException("Missing installation record.");
        using var lease = Lock(id);
        if (Recover(root, id, allUsers) is { Next: null })
        {
            return;
        }
        var previous = InstallationState.Read(root) ?? throw new InvalidDataException("Missing installation record.");
        InstallationState.Verify(previous, root, id, allUsers);
        if (!Comparer.Equals(platform.Find(id, allUsers), root))
        {
            throw new InvalidDataException("Registered installation does not match the uninstaller.");
        }
        Execute(Prepare(root, previous, null, false, 0, cancellationToken), null, null, cancellationToken);
    }

    internal static FileStream Lock(string id)
    {
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id.ToUpperInvariant())));
        var path = Path.Combine(Path.GetTempPath(), $"nano-{digest}.lock");
        return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    internal static bool TryFinishRemoval(InstallRecord record, Func<bool> registeredOrPending, Func<string, bool> deleteVerified)
    {
        FileStream lease;
        try
        {
            lease = Lock(record.Id);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        using (lease)
        {
            var directory = InstallPaths.Root(record.Directory);
            if (Path.Exists(InstallPaths.Child(directory, InstallPaths.RECEIPT)) ||
                Path.Exists(InstallPaths.Child(directory, InstallPaths.WORKSPACE)) || registeredOrPending())
            {
                throw new InvalidDataException("A new installation or pending transaction prevents uninstaller cleanup.");
            }
            var binary = InstallPaths.Child(directory, InstallPaths.UNINSTALLER);
            if (File.Exists(binary) && !deleteVerified(binary))
            {
                return false;
            }
            InstallPaths.RemoveEmpty(directory);
            return true;
        }
    }

    private static InstallChange Prepare(string root, InstallRecord? previous, InstallRecord? next, bool legacy,
        long stagingSize, CancellationToken token)
    {
        var product = next ?? previous!;
        var originals = legacy ? EnumerateTree(root).ToArray() : previous == null ? []
            : previous.Files.Append(InstallPaths.RECEIPT).Where(path => File.Exists(InstallPaths.Child(root, path))).ToArray();
        var old = originals.ToHashSet(Comparer);
        var created = new HashSet<string>(Comparer);
        foreach (var file in next?.Files ?? [])
        {
            var target = InstallPaths.Child(root, file);
            if (Directory.Exists(target) || File.Exists(target) && !old.Contains(file))
            {
                throw new IOException($"Unowned file or directory already exists: {target}");
            }
        }
        foreach (var directory in next?.Directories ?? [])
        {
            var target = InstallPaths.Child(root, directory);
            if (File.Exists(target))
            {
                throw new IOException($"A file blocks the requested directory: {target}");
            }
            if (!Directory.Exists(target))
            {
                created.Add(directory);
            }
        }
        var required = stagingSize;
        foreach (var relative in originals)
        {
            token.ThrowIfCancellationRequested();
            var path = InstallPaths.Child(root, relative);
            if (!IsRunningUninstaller(path, next))
            {
                using var handle = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
                required = checked(required + handle.Length);
            }
        }
        if (new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < required)
        {
            throw new IOException("Insufficient disk space for the staged package and rollback copy.");
        }
        return new(product.Id, root, product.AllUsers, previous, next, legacy, originals, [.. created]);
    }

    private void Execute(InstallChange change, Action<string, CancellationToken>? stageFiles,
        IProgress<InstallProgress>? progress, CancellationToken token)
    {
        var root = change.Directory;
        var workspace = InstallPaths.Child(root, InstallPaths.WORKSPACE);
        var stage = Path.Combine(workspace, "new");
        var backup = Path.Combine(workspace, "backup");
        var journal = Path.Combine(workspace, "change.json");
        var committed = Path.Combine(workspace, "committed");
        Directory.CreateDirectory(workspace);
        var tracked = false;
        try
        {
            File.WriteAllText(Path.Combine(workspace, "owner"), change.ProductId);
            Directory.CreateDirectory(stage);
            Directory.CreateDirectory(backup);
            stageFiles?.Invoke(stage, token);
            progress?.Report(new(.55, "BackingUp"));
            foreach (var relative in change.Originals)
            {
                token.ThrowIfCancellationRequested();
                var source = InstallPaths.Child(root, relative);
                if (!IsRunningUninstaller(source, change.Next))
                {
                    var destination = InstallPaths.Child(backup, relative);
                    Copy(source, destination);
                    if (change.Legacy)
                    {
                        using var old = File.OpenRead(source);
                        using var copy = File.OpenRead(destination);
                        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(old), SHA256.HashData(copy)))
                        {
                            throw new IOException($"Legacy backup verification failed for {relative}.");
                        }
                    }
                }
            }
            platform.Capture(change, workspace);
            token.ThrowIfCancellationRequested();
            platform.Track(change, true);
            tracked = true;
            InstallationState.Write(journal, change, EngineJson.Default.InstallChange);
            if (change.Legacy)
            {
                platform.Migrate(change);
                if (File.Exists(InstallPaths.Child(root, change.Next!.EntryPoint)) ||
                    File.Exists(InstallPaths.Child(root, InstallPaths.LEGACY)))
                {
                    throw new IOException("The legacy uninstaller did not remove the previous installation.");
                }
            }
            else
            {
                foreach (var relative in change.Originals)
                {
                    token.ThrowIfCancellationRequested();
                    var path = InstallPaths.Child(root, relative);
                    if (!IsRunningUninstaller(path, change.Next))
                    {
                        File.Delete(path);
                    }
                }
            }
            if (change.Next is { } next)
            {
                foreach (var directory in next.Directories)
                {
                    Directory.CreateDirectory(InstallPaths.Child(root, directory));
                }
                var count = 0;
                foreach (var relative in next.Files.Append(InstallPaths.RECEIPT))
                {
                    token.ThrowIfCancellationRequested();
                    File.Move(InstallPaths.Child(stage, relative), InstallPaths.Child(root, relative));
                    progress?.Report(new(.65 + .3 * ++count / (next.Files.Length + 1), "Installing"));
                }
            }
            token.ThrowIfCancellationRequested();
            platform.Apply(change);
            token.ThrowIfCancellationRequested();
            using var marker = new FileStream(committed, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            marker.Flush(true);
        }
        catch
        {
            if (File.Exists(journal) && !File.Exists(committed))
            {
                Rollback(change, workspace);
            }
            ClearWorkspace(workspace);
            if (tracked)
            {
                platform.Track(change, false);
            }
            InstallPaths.RemoveEmpty(root);
            throw;
        }
        Cleanup(change, workspace);
        progress?.Report(new(1, "Complete"));
    }

    private static bool IsRunningUninstaller(string path, InstallRecord? next) =>
        next == null && Comparer.Equals(path, Environment.ProcessPath) && Comparer.Equals(Path.GetFileName(path), InstallPaths.UNINSTALLER);

    internal static InstallChange? ReadChange(string root)
    {
        var journal = InstallPaths.Child(root, InstallPaths.WORKSPACE + "/change.json");
        if (!File.Exists(journal))
        {
            return null;
        }
        using var file = File.OpenRead(journal);
        return JsonSerializer.Deserialize(file, EngineJson.Default.InstallChange) ?? throw new InvalidDataException("Invalid journal.");
    }

    private InstallChange? Recover(string root, string id, bool allUsers)
    {
        var workspace = InstallPaths.Child(root, InstallPaths.WORKSPACE);
        if (!Directory.Exists(workspace))
        {
            return null;
        }
        var owner = InstallPaths.Child(workspace, "owner");
        if (!File.Exists(owner) || File.ReadAllText(owner) != id)
        {
            throw new InvalidDataException("Unrecognized transaction directory.");
        }
        var change = ReadChange(root);
        if (change == null)
        {
            ClearWorkspace(workspace);
            return null;
        }
        if (change.ProductId != id || change.AllUsers != allUsers || !Comparer.Equals(change.Directory, root))
        {
            throw new InvalidDataException("Transaction does not belong to this installation.");
        }
        foreach (var record in new[] { change.Previous, change.Next })
        {
            if (record != null)
            {
                InstallationState.Verify(record, root, id, allUsers);
            }
        }
        if (!change.Legacy && change.Originals.Except((change.Previous?.Files ?? []).Append(InstallPaths.RECEIPT), Comparer).Any() ||
            change.CreatedDirectories.Except(change.Next?.Directories ?? [], Comparer).Any())
        {
            throw new InvalidDataException("A recovery operation exceeds the recorded ownership.");
        }
        platform.ValidateRecovery(change);
        if (File.Exists(InstallPaths.Child(workspace, "committed")))
        {
            if (change.Next == null && (change.Previous == null || change.Legacy ||
                File.Exists(InstallPaths.Child(root, InstallPaths.RECEIPT)) || platform.Find(id, allUsers) != null))
            {
                throw new InvalidDataException("A committed removal conflicts with the installed product.");
            }
            Cleanup(change, workspace);
            return change;
        }
        Rollback(change, workspace);
        ClearWorkspace(workspace);
        platform.Track(change, false);
        return null;
    }

    private void Rollback(InstallChange change, string workspace)
    {
        var originals = change.Originals.ToHashSet(Comparer);
        var root = change.Directory;
        if (change.Next is { } next)
        {
            foreach (var relative in next.Files.Append(InstallPaths.RECEIPT).Where(path => !originals.Contains(path)))
            {
                if (!File.Exists(InstallPaths.Child(workspace, "new/" + relative)))
                {
                    File.Delete(InstallPaths.Child(root, relative));
                }
            }
        }
        var replaced = (change.Next?.Files ?? []).Append(InstallPaths.RECEIPT).ToHashSet(Comparer);
        foreach (var relative in change.Originals)
        {
            var target = InstallPaths.Child(root, relative);
            var source = InstallPaths.Child(workspace, "backup/" + relative);
            if (IsRunningUninstaller(target, change.Next))
            {
                continue;
            }
            if (File.Exists(target) && (!replaced.Contains(relative) || File.Exists(InstallPaths.Child(workspace, "new/" + relative))))
            {
                continue;
            }
            if (!File.Exists(source))
            {
                throw new InvalidDataException($"Missing rollback file: {relative}.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
        platform.Restore(change, workspace);
        foreach (var relative in change.CreatedDirectories.OrderByDescending(item => item.Length))
        {
            InstallPaths.RemoveEmpty(InstallPaths.Child(root, relative));
        }
    }

    private static void Copy(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination);
    }

    private static IEnumerable<string> EnumerateTree(string root)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        {
            InstallPaths.RejectLink(path);
            if (Directory.Exists(path))
            {
                foreach (var child in EnumerateTree(path))
                {
                    yield return Path.GetFileName(path) + "/" + child;
                }
            }
            else
            {
                yield return Path.GetFileName(path);
            }
        }
    }

    private void Cleanup(InstallChange change, string workspace)
    {
        ClearWorkspace(workspace);
        platform.Track(change, false);
        var retained = change.Next?.Directories.ToHashSet(Comparer) ?? [];
        foreach (var relative in (change.Previous?.OwnedDirectories ?? []).OrderByDescending(item => item.Length))
        {
            if (!retained.Contains(relative))
            {
                InstallPaths.RemoveEmpty(InstallPaths.Child(change.Directory, relative));
            }
        }
        InstallPaths.RemoveEmpty(change.Directory);
    }

    private static void ClearWorkspace(string workspace)
    {
        File.Delete(Path.Combine(workspace, "change.json"));
        Directory.Delete(workspace, true);
    }
}
