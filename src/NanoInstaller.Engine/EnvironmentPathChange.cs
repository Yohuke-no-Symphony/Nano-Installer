namespace NanoInstaller.Engine;

internal sealed record EnvironmentPathChange(string? Value, string? Ownership)
{
    private const int MAX_LENGTH = 32766;
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    internal static EnvironmentPathChange Compute(string? existing, string? ownership,
        IEnumerable<string> previous, IEnumerable<string> requested)
    {
        var owned = previous.ToHashSet(Comparer);
        owned.IntersectWith((ownership ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
        var targets = requested.ToArray();
        var desired = targets.ToHashSet(Comparer);
        var present = new HashSet<string>(Comparer);
        var retained = new List<string>();
        var segments = new List<string>();
        if (!string.IsNullOrEmpty(existing))
        {
            foreach (var segment in existing.Split(';'))
            {
                if (owned.Remove(segment))
                {
                    if (!desired.Contains(segment))
                    {
                        continue;
                    }
                    retained.Add(segment);
                }
                segments.Add(segment);
                present.Add(Normalize(segment));
            }
        }
        foreach (var directory in targets)
        {
            if (directory.IndexOfAny([';', '%']) >= 0)
            {
                throw new InvalidDataException("PATH entries cannot contain semicolons or percent signs.");
            }
            if (present.Add(Normalize(directory)))
            {
                segments.Add(directory);
                retained.Add(directory);
            }
        }
        var value = segments.Count == 0 && existing != "" ? null : string.Join(';', segments);
        if (value?.Length > MAX_LENGTH)
        {
            throw new InvalidDataException("The resulting PATH is too long.");
        }
        return new(value, retained.Count > 0 ? string.Join(';', retained) : null);
    }

    internal EnvironmentPathChange Rollback(EnvironmentPathChange before, EnvironmentPathChange current)
    {
        if (before == this || current.Ownership != Ownership)
        {
            return current;
        }
        if (current.Value == Value || current.Value == before.Value)
        {
            return before;
        }
        if (Ownership == before.Ownership)
        {
            return current;
        }
        var original = (before.Ownership ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        var owned = (Ownership ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        var added = owned.Except(original, Comparer).ToHashSet(StringComparer.Ordinal);
        var segments = current.Value?.Split(';') ?? [];
        var counts = segments.CountBy(Normalize, Comparer).ToDictionary(Comparer);
        var remaining = segments.Where(segment => !added.Contains(segment) || counts[Normalize(segment)] != 1).ToArray();
        var retained = original.Intersect(owned, Comparer).Intersect(remaining, Comparer).ToArray();
        return new(remaining.Length > 0 ? string.Join(';', remaining) : null,
            retained.Length > 0 ? string.Join(';', retained) : null);
    }

    private static string Normalize(string segment)
    {
        var text = segment.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            text = text[1..^1];
        }
        return text.Replace('/', '\\').TrimEnd('\\');
    }
}
