using NanoInstaller.Core;

namespace NanoInstaller.Engine.Tests;

public sealed class SelectionTests
{
    /// <summary>A selected handler must never activate a disabled launch action with the same identifier.</summary>
    [Fact]
    public void LaunchRequiresASelectedLaunchAndUsesOnlyPackageArguments()
    {
        var plan = new InstallPlan
        {
            Setup = new() { ["Id"] = "Example", ["Name"] = "Example", ["EntryPoint"] = "App.exe" },
            Actions = [new("App", new()
            {
                ["Type"] = "Launch", ["Target"] = "Tool.exe", ["Arguments"] = "--welcome",
                ["Condition"] = "Task.DesktopShortcut"
            })],
            FileAssociations = [new("App", new() { ["Extension"] = ".project" })]
        };
        PackageFile[] files = [new("App.exe", 1, ""), new("Tool.exe", 1, ""), new("Uninstall.exe", 1, "")];
        var disabled = InstallSelection.Resolve(plan, files, new("Example", false, false));
        Assert.Equal("FileAssociation", Assert.Single(disabled.Actions).Get("Type"));
        Assert.Null(disabled.ResolveLaunch(plan));
        var enabled = InstallSelection.Resolve(plan, files, new("Example", false, true));
        var altered = enabled with
        {
            Actions = [new("App", new() { ["Type"] = "Launch", ["Target"] = "Other.exe", ["Arguments"] = "--other" })]
        };
        Assert.Same(plan.Actions[0], altered.ResolveLaunch(plan));
    }

    [Fact]
    public void ResolvesRequiredComponentsAndConditionalTasks()
    {
        var plan = new InstallPlan
        {
            Setup = new() { ["Id"] = "Studio", ["Name"] = "Studio", ["EntryPoint"] = "Studio.exe" },
            Components = [new("Studio", new() { ["Required"] = "true" }), new("Extra", new())],
            Tasks = [new("AddToPath", new() { ["Selected"] = "true" })],
            Actions = [new("Register", new() { ["Type"] = "AddToPath", ["Target"] = "cli", ["Condition"] = "Task.AddToPath" })]
        };
        PackageFile[] files =
        [
            new("Studio.exe", 2, "", "Studio"),
            new("Uninstall.exe", 4, ""),
            new("cli/builder.exe", 6, "", "", "Scope == 'CurrentUser'"),
            new("bonus.txt", 1, "", "Extra")
        ];
        var result = InstallSelection.Resolve(plan, files, new("Example", false, false));
        Assert.Equal(12, result.Size);
        Assert.DoesNotContain("bonus.txt", result.Files);
        Assert.Contains("cli", result.Directories);
        Assert.Single(result.Actions);
        Assert.DoesNotContain(result.Shortcuts, link => link.Get("Location") == "Desktop");
        var other = InstallSelection.Resolve(plan, files, new("Example", true, true, Components: ["Extra"], Tasks: []));
        Assert.Empty(other.Actions);
        Assert.Contains("bonus.txt", other.Files);
        Assert.DoesNotContain("cli/builder.exe", other.Files);
    }
}
