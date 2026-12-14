namespace NanoInstaller.Core;

/// <summary>A named element in the install plan.</summary>
public sealed record PlanItem(string Id, Dictionary<string, string> Values)
{
    /// <summary>Reads an element property or returns the specified default.</summary>
    public string Get(string key, string fallback = "") => Values.GetValueOrDefault(key, fallback);
}
