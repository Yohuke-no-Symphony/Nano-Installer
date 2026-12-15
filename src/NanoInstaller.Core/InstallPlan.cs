using System.Globalization;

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
    public Dictionary<string, string> Computed { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PlanItem> UninstallActions { get; init; } = [];
    public Dictionary<string, string> VariableTypes { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Languages { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PlanItem> Pages { get; init; } = [];
    public List<PlanItem> Controls { get; init; } = [];
    public List<PlanItem> Components { get; init; } = [];
    public List<PlanItem> Tasks { get; init; } = [];
    public List<PlanItem> Shortcuts { get; init; } = [];
    public List<PlanItem> FileAssociations { get; set; } = [];
    public List<PlanItem> UrlProtocols { get; set; } = [];
    public List<PlanItem> Registry { get; init; } = [];
    public List<PlanItem> Actions { get; init; } = [];
    public List<PlanItem> Prerequisites { get; set; } = [];
    public List<PlanItem> Files { get; init; } = [];
    public List<PlanItem> Directories { get; init; } = [];

    /// <summary>Lists the UI languages available for both interactive and unattended selections.</summary>
    public string[] SupportedLanguages() => Languages.GetValueOrDefault("Supported", "en-US,zh-CN,ja-JP")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(item => item is "en-US" or "zh-CN" or "ja-JP").Distinct().DefaultIfEmpty("en-US").ToArray();

    /// <summary>Resolves an explicit or saved choice before the project default and system locale.</summary>
    public string ResolveLanguage(string? requested)
    {
        var languages = SupportedLanguages();
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return languages.FirstOrDefault(item => item.Equals(requested, StringComparison.OrdinalIgnoreCase))
            ?? languages.FirstOrDefault(item => item == Languages.GetValueOrDefault("Default"))
            ?? languages.FirstOrDefault(item => item.StartsWith(culture, StringComparison.OrdinalIgnoreCase)) ?? languages[0];
    }

    /// <summary>Reads a setup property or returns the specified default.</summary>
    public string Get(string key, string fallback = "") => Setup.GetValueOrDefault(key, fallback);
}
