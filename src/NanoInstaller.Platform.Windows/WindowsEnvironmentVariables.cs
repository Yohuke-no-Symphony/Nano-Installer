using System.Text.Json;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Engine;
using static NanoInstaller.Platform.Windows.WindowsRegistration;

namespace NanoInstaller.Platform.Windows;

internal sealed class WindowsEnvironmentVariables(InstallChange change)
{
    private const string OWNERS = "NanoEnvironmentVariables";
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    private readonly string environment = EnvironmentKey(change.AllUsers);
    private readonly string registration = Key(change.ProductId);

    internal bool Active => change.Previous?.Actions.Any(EnvironmentVariableChange.IsVariable) == true ||
        change.Next?.Actions.Any(EnvironmentVariableChange.IsVariable) == true;

    internal void Capture(RegistryKey root, List<RegistryEntry> backup, EnvironmentConflictPolicy policy)
    {
        if (!Active)
        {
            return;
        }
        var previous = EnvironmentVariableChange.Entries(change.Previous);
        var next = EnvironmentVariableChange.Entries(change.Next);
        var inventory = Read(root, registration, OWNERS);
        if (inventory.Kind != RegistryValueKind.String ||
            backup.Any(item => Comparer.Equals(item.Path, registration) && Comparer.Equals(item.Name, OWNERS)))
        {
            throw new InvalidDataException("Unexpected environment variable inventory.");
        }
        var owned = Owners(inventory.Value, previous);
        var updates = new List<EnvironmentVariableChange>();
        foreach (var name in previous.Keys.Union(next.Keys, Comparer))
        {
            var current = Current(root, name);
            if (current == null)
            {
                if (!previous.ContainsKey(name) && policy != EnvironmentConflictPolicy.Keep)
                {
                    throw new InvalidDataException($"Environment variable '{name}' is not a string.");
                }
                continue;
            }
            var update = EnvironmentVariableChange.Resolve(name, previous.GetValueOrDefault(name), next.GetValueOrDefault(name),
                current, owned.GetValueOrDefault(name)?.Original, policy,
                variable => WindowsAccess.ConfirmEnvironmentReplacement(change.Next!, variable));
            if (update != null)
            {
                updates.Add(update);
            }
        }
        backup.Add(inventory with { VariableChanges = [.. updates] });
    }

    internal void Apply(RegistryKey root, RegistryEntry snapshot)
    {
        var updates = snapshot.VariableChanges!;
        var before = snapshot with { VariableChanges = null };
        var after = before with { Value = Inventory(updates) };
        if (Read(root, registration, OWNERS) != before ||
            updates.Any(update => Current(root, update.Name) != update.Before))
        {
            throw new IOException("An environment variable changed during installation. Retry with the updated environment.");
        }
        if (before != after)
        {
            Write(root, after);
        }
        var changed = false;
        foreach (var update in updates)
        {
            if (update.Before != update.After)
            {
                if (Current(root, update.Name) != update.Before)
                {
                    throw new IOException($"Environment variable '{update.Name}' changed during installation.");
                }
                Set(root, update.Name, update.After);
                changed = true;
            }
        }
        if (changed)
        {
            WindowsAccess.BroadcastEnvironment();
        }
    }

    internal void Restore(RegistryKey root, RegistryEntry snapshot)
    {
        var updates = snapshot.VariableChanges!;
        var before = snapshot with { VariableChanges = null };
        var after = before with { Value = Inventory(updates) };
        if (Read(root, registration, OWNERS) != after)
        {
            return;
        }
        var changed = false;
        foreach (var update in updates)
        {
            if (update.CanRestore(Current(root, update.Name)))
            {
                Set(root, update.Name, update.Before);
                changed = true;
            }
        }
        if (after != before)
        {
            Write(root, before);
        }
        if (changed)
        {
            WindowsAccess.BroadcastEnvironment();
        }
    }

    private static Dictionary<string, EnvironmentVariableOwner> Owners(string? raw, Dictionary<string, string> previous)
    {
        if (raw == null)
        {
            return new(Comparer);
        }
        var owners = JsonSerializer.Deserialize(raw, RegistryJson.Default.VariableOwners);
        if (owners is not { Count: > 0 } || owners.Any(pair => pair.Value?.Original == null ||
            !previous.TryGetValue(pair.Key, out var value) || pair.Value.Installed != value))
        {
            throw new InvalidDataException("Environment variable inventory does not match the previous installation.");
        }
        return new(owners, Comparer);
    }

    private static string? Inventory(EnvironmentVariableChange[] updates)
    {
        var owners = updates.Where(update => update.Original != null)
            .ToDictionary(update => update.Name, update => new EnvironmentVariableOwner(update.After.Value!, update.Original!), Comparer);
        return owners.Count == 0 ? null : JsonSerializer.Serialize(owners, RegistryJson.Default.VariableOwners);
    }

    private EnvironmentVariableValue? Current(RegistryKey root, string name)
    {
        if (!EnvironmentVariableRules.IsName(name))
        {
            throw new InvalidDataException("Invalid environment variable name.");
        }
        using var key = root.OpenSubKey(environment);
        if (key == null || !key.GetValueNames().Contains(name, Comparer))
        {
            return new(null);
        }
        var kind = key.GetValueKind(name);
        return kind is RegistryValueKind.String or RegistryValueKind.ExpandString &&
            key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string text
            ? new(text, kind == RegistryValueKind.ExpandString) : null;
    }

    private void Set(RegistryKey root, string name, EnvironmentVariableValue value)
    {
        var kind = value.Expandable ? RegistryValueKind.ExpandString : RegistryValueKind.String;
        Write(root, new(environment, name, value.Value, kind), removeEmptyKey: false);
    }
}
