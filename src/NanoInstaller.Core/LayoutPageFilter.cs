namespace NanoInstaller.Core;

/// <summary>Interprets the optional OnPage list on shared layout controls.</summary>
public static class LayoutPageFilter
{
    /// <summary>Returns the referenced page IDs, retaining empty entries in malformed lists for validation.</summary>
    public static string[] Parse(string filter) =>
        filter.Length == 0 ? [] : filter.Split(',', StringSplitOptions.TrimEntries);

    /// <summary>Allows every page when the control has no page restriction.</summary>
    public static bool Matches(string filter, string pageId) =>
        filter.Length == 0 || Parse(filter).Contains(pageId, StringComparer.OrdinalIgnoreCase);
}
