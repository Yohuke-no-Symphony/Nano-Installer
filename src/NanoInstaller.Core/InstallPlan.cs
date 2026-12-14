namespace NanoInstaller.Core;

/// <summary>Versioned, declarative instructions consumed by the wizard and the installer.</summary>
public sealed record InstallPlan
{
    public int SchemaVersion { get; init; } = 1;
    public Dictionary<string, string> Window { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Layout { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PlanItem> Styles { get; set; } = [];
    public Dictionary<string, string> Setup { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Theme { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Output { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Upgrade { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Uninstall { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Signing { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Variables { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> VariableTypes { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Languages { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PlanItem> Pages { get; init; } = [];
    public List<PlanItem> Controls { get; init; } = [];
    public List<PlanItem> Components { get; init; } = [];
    public List<PlanItem> Tasks { get; init; } = [];
    public List<PlanItem> Shortcuts { get; init; } = [];
    public List<PlanItem> Registry { get; init; } = [];
    public List<PlanItem> Actions { get; init; } = [];
    public List<PlanItem> Files { get; init; } = [];
    public List<PlanItem> Directories { get; init; } = [];

    /// <summary>Reads a setup property or returns the specified default.</summary>
    public string Get(string key, string fallback = "") => Setup.GetValueOrDefault(key, fallback);
}
