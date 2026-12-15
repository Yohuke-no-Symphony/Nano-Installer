using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Engine.Tests;

/// <summary>Exercises environment variable ownership without modifying the host environment.</summary>
public sealed class EnvironmentVariableTests
{
    private const string NAME = "EDITOR_HOME";
    private const string REQUESTED = @"D:\New App";
    private static readonly EnvironmentVariableValue missing = new(null);
    private static readonly EnvironmentVariableValue external = new(@"%USERPROFILE%\tools", true);
    private static readonly EnvironmentVariableValue installed = new(REQUESTED);

    /// <summary>Overrides are per invocation and unattended upgrades never require confirmation by default.</summary>
    [Theory]
    [InlineData("", EnvironmentConflictPolicy.Ask)]
    [InlineData("/S", EnvironmentConflictPolicy.Keep)]
    [InlineData("--upgrade", EnvironmentConflictPolicy.Keep)]
    [InlineData("/S /OnConflict=Overwrite", EnvironmentConflictPolicy.Overwrite)]
    [InlineData("/OnConflict=Fail --upgrade", EnvironmentConflictPolicy.Fail)]
    [InlineData("/onconflict=KEEP", EnvironmentConflictPolicy.Keep)]
    public void ParsesConflictPolicy(string switches, EnvironmentConflictPolicy expected)
    {
        var command = InstallCommand.Parse(switches.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(expected, command.OnConflict);
    }

    /// <summary>Only the three public policies are legal and an invocation gets a single policy.</summary>
    [Theory]
    [InlineData("/OnConflict=")]
    [InlineData("/OnConflict=Ask")]
    [InlineData("/OnConflict=1")]
    [InlineData("/OnConflict=Overwrite /OnConflict=Keep")]
    public void RejectsInvalidConflictPolicies(string switches)
    {
        Assert.Throws<ArgumentException>(() => InstallCommand.Parse(switches.Split(' ')));
        Assert.Throws<ArgumentException>(() => InstallCommand.Parse(["/OnConflict=Keep"], uninstall: true));
    }

    /// <summary>Selection applies tasks and substitutes trusted fields only once.</summary>
    [Fact]
    public void ResolvesSelectedValuesWithoutPersistingConflictPolicy()
    {
        var plan = Project();
        var command = InstallCommand.Parse(["/S", "/Task=Tools", "/OnConflict=Overwrite"]);
        var options = command.ResolveOptions(plan, new(@"C:\{scope}\App", false, false));
        var record = InstallSelection.Resolve(plan, Files(), options);
        Assert.Equal(@"C:\{scope}\App\CurrentUser", EnvironmentVariableChange.Entries(record)[NAME]);
        var json = JsonSerializer.Serialize(record, EngineJson.Default.InstallRecord);
        Assert.DoesNotContain("OnConflict", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Overwrite", json, StringComparison.OrdinalIgnoreCase);
        var read = JsonSerializer.Deserialize(json, EngineJson.Default.InstallRecord)!;
        Assert.Equal(json, JsonSerializer.Serialize(read, EngineJson.Default.InstallRecord));
        Assert.Empty(EnvironmentVariableChange.Entries(InstallSelection.Resolve(plan, Files(), options with { Tasks = [] })));
    }

    /// <summary>Runtime validation independently guards PATH, aliases, and invalid or duplicate names.</summary>
    [Theory]
    [InlineData("Path", "value")]
    [InlineData("pATH", "value")]
    [InlineData("1BAD", "value")]
    [InlineData("A=B", "value")]
    [InlineData("A\\B", "value")]
    [InlineData("BAD NAME", "value")]
    [InlineData("APP", "  ")]
    [InlineData("APP", "\n")]
    [InlineData("editor_home", "duplicate")]
    public void RejectsMalformedOrDuplicateActions(string name, string value)
    {
        var plan = Project();
        plan.Actions.Add(new("Second", new() { ["Type"] = "SetVariable", ["Name"] = name, ["Value"] = value }));
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, Files(), new("App", false, false, Tasks: ["Tools"])));
    }

    /// <summary>Rejects conflicting destinations and checks the length after directory expansion.</summary>
    [Fact]
    public void ValidatesVariableDestinationsAndExpandedLength()
    {
        var plan = Project();
        var options = new InstallOptions(REQUESTED, false, false, Tasks: ["Tools"]);
        var item = Assert.Single(plan.Actions);
        item.Values["Target"] = ".";
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, Files(), options));
        item.Values.Remove("Target");
        item.Values["Value"] = new string('x', 32761) + "{app}";
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, Files(), options));
        item.Values["Value"] = new string('x', 32766);
        Assert.Equal(32766, EnvironmentVariableChange.Entries(InstallSelection.Resolve(plan, Files(), options))[NAME].Length);
    }

    /// <summary>Existing equal text stays unowned, even if its registry type differs.</summary>
    [Fact]
    public void SkipsEqualOrKeptValuesWithoutClaimingThem()
    {
        Assert.Null(Resolve(null, REQUESTED, new(REQUESTED, true), null, EnvironmentConflictPolicy.Fail));
        Assert.Null(Resolve(null, REQUESTED, external, null, EnvironmentConflictPolicy.Keep));
        Assert.Throws<IOException>(() => Resolve(null, REQUESTED, external, null, EnvironmentConflictPolicy.Fail));
        Assert.Null(Resolve(REQUESTED, null, installed, null));
    }

    /// <summary>An interactive choice affects only this variable and is made only on conflict.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AsksOnlyOnAConflictingExternalValue(bool overwrite)
    {
        var count = 0;
        var result = EnvironmentVariableChange.Resolve(NAME, null, REQUESTED, external, null, EnvironmentConflictPolicy.Ask, name =>
        {
            Assert.Equal(NAME, name);
            count++;
            return overwrite;
        });
        Assert.Equal(1, count);
        Assert.Equal(overwrite, result != null);
        Assert.Equal(overwrite ? external : null, result?.Original);
    }

    /// <summary>Owned updates preserve the first value, including expandable text, until deselection or uninstall.</summary>
    [Fact]
    public void UpgradesAndRestoresOriginalValueAndType()
    {
        var added = Resolve(null, REQUESTED, external, null, EnvironmentConflictPolicy.Overwrite)!;
        Assert.Equal(installed, added.After);
        Assert.Equal(external, added.Original);
        var changed = Resolve(REQUESTED, "second", installed, added.Original)!;
        Assert.Equal(external, changed.Original);
        var removal = Resolve("second", null, changed.After, changed.Original)!;
        Assert.Equal(external, removal.After);
        Assert.Null(removal.Original);
        Assert.True(removal.CanRestore(external));
        Assert.False(removal.CanRestore(missing));
        Assert.False(removal.CanRestore(external with { Expandable = false }));
    }

    /// <summary>New variables are removed on uninstall while deleted or modified values are never reclaimed.</summary>
    [Fact]
    public void PreservesUserChangesDuringUpgradesAndUninstall()
    {
        var created = Resolve(null, REQUESTED, missing, null)!;
        Assert.Equal(missing, created.Original);
        Assert.Equal(missing, Resolve(REQUESTED, null, installed, created.Original)!.After);
        foreach (var current in new[] { missing, external, installed with { Expandable = true } })
        {
            Assert.Null(Resolve(REQUESTED, "second", current, missing, EnvironmentConflictPolicy.Overwrite));
            Assert.Null(Resolve(REQUESTED, null, current, missing));
            Assert.False(created.CanRestore(current));
        }
    }

    /// <summary>Round-trips the durable snapshot and protects external updates before and after Windows writes.</summary>
    [Fact]
    public void RecoversTypedValuesInsideAnIsolatedWindowsRegistryRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            VerifyRegistryTransaction();
        }
    }

    [SupportedOSPlatform("windows")]
    private static void VerifyRegistryTransaction()
    {
        var fixture = $@"Software\NanoEnvironmentTest-{Guid.NewGuid():N}";
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(fixture);
            var environment = WindowsRegistration.EnvironmentKey(false);
            var original = new RegistryEntry(environment, NAME, external.Value, RegistryValueKind.ExpandString);
            var changed = new RegistryEntry(environment, NAME, "User edit");
            WindowsRegistration.Write(root, original);
            var options = new InstallOptions(REQUESTED, false, false, Tasks: ["Tools"]);
            var record = InstallSelection.Resolve(Project(), Files(), options);
            var install = new InstallChange(record.Id, record.Directory, false, null, record, false, [], []);
            var variables = new WindowsEnvironmentVariables(install);
            var backup = new List<RegistryEntry>();
            variables.Capture(root, backup, EnvironmentConflictPolicy.Overwrite);
            var json = JsonSerializer.Serialize(backup.ToArray(), RegistryJson.Default.RegistryEntryArray);
            var snapshot = Assert.Single(JsonSerializer.Deserialize(json, RegistryJson.Default.RegistryEntryArray)!);

            WindowsRegistration.Write(root, changed);
            Assert.Throws<IOException>(() => variables.Apply(root, snapshot));
            variables.Restore(root, snapshot);
            Assert.Equal(changed, WindowsRegistration.Read(root, environment, NAME));

            WindowsRegistration.Write(root, original);
            variables.Apply(root, snapshot);
            var expected = new RegistryEntry(environment, NAME, REQUESTED + @"\CurrentUser");
            Assert.Equal(expected, WindowsRegistration.Read(root, environment, NAME));
            var uninstall = new WindowsEnvironmentVariables(install with { Previous = record, Next = null });
            backup.Clear();
            uninstall.Capture(root, backup, EnvironmentConflictPolicy.Keep);
            var removal = Assert.Single(backup);
            uninstall.Apply(root, removal);
            Assert.Equal(original, WindowsRegistration.Read(root, environment, NAME));
            uninstall.Restore(root, removal);
            Assert.Equal(expected, WindowsRegistration.Read(root, environment, NAME));
            WindowsRegistration.Write(root, changed);
            variables.Restore(root, snapshot);
            Assert.Equal(changed, WindowsRegistration.Read(root, environment, NAME));
            Assert.Null(WindowsRegistration.Read(root, snapshot.Path, snapshot.Name).Value);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(fixture, throwOnMissingSubKey: false);
        }
    }

    private static EnvironmentVariableChange? Resolve(string? previous, string? requested,
        EnvironmentVariableValue current, EnvironmentVariableValue? original,
        EnvironmentConflictPolicy policy = EnvironmentConflictPolicy.Ask) =>
        EnvironmentVariableChange.Resolve(NAME, previous, requested, current, original, policy,
            _ => throw new InvalidOperationException("Unexpected conflict prompt."));

    private static PackageFile[] Files() => [new("App.exe", 1, ""), new("Uninstall.exe", 1, "")];

    private static InstallPlan Project() => new()
    {
        Setup = new() { ["Id"] = "Example", ["Name"] = "Example", ["EntryPoint"] = "App.exe" },
        Tasks = [new("Tools", new())],
        Actions = [new("Home", new()
        {
            ["Type"] = "SetVariable", ["Name"] = NAME, ["Value"] = @"{APP}\{scope}", ["Condition"] = "Task.Tools"
        })]
    };
}
