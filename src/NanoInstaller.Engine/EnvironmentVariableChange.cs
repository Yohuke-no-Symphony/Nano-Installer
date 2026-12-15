using NanoInstaller.Core;

namespace NanoInstaller.Engine;

internal sealed record EnvironmentVariableChange(string Name, EnvironmentVariableValue Before,
    EnvironmentVariableValue After, EnvironmentVariableValue? Original)
{
    internal static bool IsVariable(PlanItem item) =>
        item.Get("Type").Equals("SetVariable", StringComparison.OrdinalIgnoreCase);

    internal static string Validate(PlanItem item, InstallOptions options, ISet<string> names)
    {
        var name = item.Get("Name");
        var value = item.Get("Value");
        if (!EnvironmentVariableRules.IsName(name) || !names.Add(name) || !EnvironmentVariableRules.IsValue(value) ||
            item.Values.ContainsKey("Target"))
        {
            throw new InvalidDataException($"Invalid or duplicate environment variable '{item.Id}'.");
        }
        var expanded = EnvironmentVariableRules.Expand(value, options.Directory, options.Scope);
        if (!EnvironmentVariableRules.IsValue(expanded))
        {
            throw new InvalidDataException($"Invalid expanded value for '{name}'.");
        }
        return expanded;
    }

    internal static Dictionary<string, string> Entries(InstallRecord? record)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (record != null)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in record.Actions.Where(IsVariable))
            {
                result.Add(item.Get("Name"), Validate(item, record.Options, names));
            }
        }
        return result;
    }

    internal static EnvironmentVariableChange? Resolve(string name, string? previous, string? requested,
        EnvironmentVariableValue current, EnvironmentVariableValue? original, EnvironmentConflictPolicy policy,
        Func<string, bool> confirm)
    {
        if (previous != null)
        {
            if (original == null || current != new EnvironmentVariableValue(previous))
            {
                return null;
            }
            return requested == null ? new(name, current, original, null) : new(name, current, new(requested), original);
        }
        if (requested == null || current.Value == requested)
        {
            return null;
        }
        if (current.Value != null)
        {
            var overwrite = policy switch
            {
                EnvironmentConflictPolicy.Keep => false,
                EnvironmentConflictPolicy.Overwrite => true,
                EnvironmentConflictPolicy.Ask => confirm(name),
                EnvironmentConflictPolicy.Fail => throw new IOException($"Environment variable '{name}' already exists."),
                _ => throw new ArgumentOutOfRangeException(nameof(policy))
            };
            if (!overwrite)
            {
                return null;
            }
        }
        return new(name, current, new(requested), current);
    }

    internal bool CanRestore(EnvironmentVariableValue? current) => Before != After && current == After;
}
