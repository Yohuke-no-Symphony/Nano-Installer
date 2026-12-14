using NanoInstaller.Core;

namespace NanoInstaller.Engine.Tests;

/// <summary>Confirms the engine consumes effective selections independent of source order.</summary>
public sealed class ExpressionSelectionTests
{
    /// <summary>Silent installation resolves the same effective language as an interactive request.</summary>
    [Theory]
    [InlineData(null, "ja-JP")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("de-DE", "ja-JP")]
    public void LanguageMatchesWizardDefaults(string? requested, string expected)
    {
        var plan = new InstallPlan
        {
            Setup = new() { ["Id"] = "Example", ["Name"] = "Example", ["EntryPoint"] = "App.exe" },
            Languages = new() { ["Supported"] = "zh-CN,ja-JP", ["Default"] = "ja-JP" },
            Tasks = [new("Local", new() { ["Selected"] = "true", ["Condition"] = "Language == 'ja-JP'" })]
        };
        PackageFile[] files = [new("App.exe", 1, ""), new("Uninstall.exe", 1, "")];
        var result = InstallSelection.Resolve(plan, files, new("Example", false, false, Language: requested));
        Assert.Equal(expected, result.Options.Language);
        Assert.Equal(expected == "ja-JP", result.Options.Tasks!.Contains("Local"));
    }

    /// <summary>Choice dependencies and computed values gate both installation and uninstall candidates.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResolvesTransitiveAvailability(bool enabled)
    {
        var plan = new InstallPlan
        {
            Setup = new() { ["Id"] = "Example", ["Name"] = "Example", ["EntryPoint"] = "App.exe" },
            Variables = new() { ["Enabled"] = "false" },
            VariableTypes = new() { ["Enabled"] = "bool" },
            Computed = new() { ["Tools"] = "Component.Optional && !Task.DesktopShortcut" },
            Components = [new("Optional", new() { ["Required"] = "true", ["Condition"] = "Task.Later" })],
            Tasks = [new("Later", new() { ["Selected"] = "true", ["Condition"] = "Enabled" })],
            Actions = [new("Start", new() { ["Type"] = "Launch", ["Condition"] = "Computed.Tools" })],
            Uninstall = new() { ["CleanupText"] = "Clear data", ["CleanupText.zh-CN"] = "清理数据" },
            UninstallActions = [new("Data", new()
            {
                ["Type"] = "RemoveDirectory", ["Root"] = "ProductAppData", ["Target"] = ".",
                ["Condition"] = "Uninstall.Cleanup && Computed.Tools"
            })]
        };
        PackageFile[] files = [new("App.exe", 1, ""), new("Uninstall.exe", 1, ""), new("Tools.exe", 5, "", "Optional")];
        var result = InstallSelection.Resolve(plan, files,
            new("Example", false, false, Variables: new() { ["Enabled"] = enabled.ToString() }));
        Assert.Equal(enabled, result.Files.Contains("Tools.exe"));
        Assert.Equal(enabled, result.Options.Components!.Contains("Optional"));
        Assert.Equal(enabled, result.Actions.Any());
        Assert.Equal(enabled, result.UninstallActions.Any());
        Assert.Equal("清理数据", result.CleanupText["CleanupText.zh-CN"]);
    }
}
