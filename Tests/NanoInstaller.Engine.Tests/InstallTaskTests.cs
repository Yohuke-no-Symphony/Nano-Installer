using NanoInstaller.Core;

namespace NanoInstaller.Engine.Tests;

/// <summary>Checks command-line choices against project defaults and upgrade receipts.</summary>
public sealed class InstallTaskTests
{
    private readonly InstallPlan plan = new()
    {
        Setup = new() { ["Id"] = "Example", ["Name"] = "Example", ["EntryPoint"] = "App.exe" },
        Tasks =
        [
            new("AddToPath", new()),
            new("AssociateProject", new()),
            new("Tools.Default", new() { ["Selected"] = "true" }),
            new("Required", new() { ["Required"] = "true" }),
            new("Machine", new() { ["Condition"] = "Scope == 'AllUsers'" })
        ],
        Actions = [new("Path", new() { ["Type"] = "AddToPath", ["Condition"] = "Task.AddToPath" })]
    };

    private InstallRecord Resolve(InstallOptions options, params string[] arguments)
    {
        var defaults = InstallCommand.Parse(arguments).ResolveOptions(plan, options);
        return InstallSelection.Resolve(plan, [new("App.exe", 1, ""), new("Uninstall.exe", 1, "")], defaults);
    }

    /// <summary>Named overrides retain other defaults and cannot enable an unavailable task.</summary>
    [Fact]
    public void MergesExplicitChoicesWithProjectDefaults()
    {
        var record = Resolve(new("Demo", false, true), "/S", "/NoDesktopShortcut", "/ADDTOPATH",
            "/task=associateproject", "/Task=Machine");
        Assert.False(record.Options.DesktopShortcut);
        Assert.Equal(["AddToPath", "AssociateProject", "Tools.Default", "Required"], record.Options.Tasks!);
        Assert.Equal("Path", Assert.Single(record.Actions).Id);
        Assert.DoesNotContain(record.Shortcuts, item => item.Get("Location") == "Desktop");
    }

    /// <summary>An upgrade retains disabled defaults and changes only the requested options.</summary>
    [Fact]
    public void ReusesSavedChoicesUnlessOverridden()
    {
        var saved = new InstallOptions("Demo", true, true, Tasks: ["AddToPath", "AssociateProject", "Machine", "Obsolete"]);
        var kept = Resolve(saved, "--upgrade");
        Assert.True(kept.Options.DesktopShortcut);
        Assert.Equal(["AddToPath", "AssociateProject", "Required", "Machine"], kept.Options.Tasks!);
        Assert.Single(kept.Actions);
        var changed = Resolve(saved, "--upgrade", "/NoAddToPath", "/NoTask=AssociateProject", "/Task=tools.default");
        Assert.Equal(["Tools.Default", "Required", "Machine"], changed.Options.Tasks!);
        Assert.Empty(changed.Actions);
        var empty = Resolve(saved with { Tasks = [] }, "/S", "/Task=addtopath");
        Assert.Equal(["AddToPath", "Required"], empty.Options.Tasks!);
    }

    /// <summary>Undeclared tasks and attempts to deselect mandatory choices fail before installation.</summary>
    [Theory]
    [InlineData("/Task=Missing")]
    [InlineData("/NoTask=missing")]
    [InlineData("/NoTask=REQUIRED")]
    [InlineData("/Task=DesktopShortcut")]
    public void RejectsUnsupportedChoices(string argument)
    {
        Assert.Throws<ArgumentException>(() => Resolve(new("Demo", false, false), argument));
    }

    /// <summary>PATH shorthand cannot add a task to a project that did not opt in.</summary>
    [Fact]
    public void RequiresPathTaskDeclaration()
    {
        plan.Tasks.Clear();
        Assert.Throws<ArgumentException>(() => Resolve(new("Demo", false, false), "/AddToPath"));
    }

    /// <summary>Switch aliases share one case-insensitive choice per task.</summary>
    [Theory]
    [InlineData("/DesktopShortcut /NoDesktopShortcut")]
    [InlineData("/NoDesktopShortcut /DesktopShortcut")]
    [InlineData("/AddToPath /NoAddToPath")]
    [InlineData("/NoTask=ADDTOPATH /AddToPath")]
    [InlineData("/Task=AddToPath /AddToPath")]
    [InlineData("/Task=One /NoTask=one")]
    [InlineData("/Task=")]
    [InlineData("/NoTask=")]
    [InlineData("/Task=bad..id")]
    [InlineData("/Task=one,two")]
    [InlineData("/NoTask=../other")]
    [InlineData("/S /AllUsers --operation 1bfb42eb091d48e19efb11cf5557bc0d /Task=Demo")]
    public void RejectsMalformedOrDuplicateSwitches(string arguments)
    {
        Assert.Throws<ArgumentException>(() => InstallCommand.Parse(arguments.Split(' ')));
    }

    /// <summary>Installation-only switches are rejected by the uninstaller.</summary>
    [Theory]
    [InlineData("/NoDesktopShortcut")]
    [InlineData("/AddToPath")]
    [InlineData("/NoAddToPath")]
    [InlineData("/Task=One")]
    [InlineData("/NoTask=One")]
    public void RejectsInstallOptionsDuringUninstall(string argument)
    {
        Assert.Throws<ArgumentException>(() => InstallCommand.Parse([argument], uninstall: true));
    }
}
