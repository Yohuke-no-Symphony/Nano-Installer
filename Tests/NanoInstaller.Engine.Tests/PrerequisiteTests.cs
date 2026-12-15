using System.Runtime.Versioning;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Engine.Tests;

/// <summary>Exercises prerequisite selection, elevation and process arguments without launching any installer.</summary>
public sealed class PrerequisiteTests
{
    private static PlanItem Package(string id, bool admin = false, string hive = "HKLM") => new(id, new()
    {
        ["Name"] = "Package " + id,
        ["Source"] = id + ".exe",
        ["RequireAdmin"] = admin.ToString(),
        ["DetectKey"] = @"Software\Vendor\Runtime",
        ["DetectHive"] = hive
    });

    /// <summary>Execution preserves declaration order and continues after a successful restart request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RunsOnlyMissingInstallersInOrder(bool localRestart)
    {
        List<string> events = [];
        var runner = new PrerequisiteRunner(false, item => item.Id == "Skip", item =>
        {
            events.Add("local " + item.Id);
            return item.Id == "First" && localRestart ? 3010 : 0;
        });
        var last = Package("Last");
        last.Values.Remove("Name");
        var reboot = runner.Run([Package("First"), Package("Skip", true), Package("Admin", true), last], id =>
        {
            events.Add("elevated " + id);
            return !localRestart;
        }, default, events.Add);
        Assert.True(reboot);
        Assert.Equal(["Package First", "local First", "Package Admin", "elevated Admin", "Last", "local Last"], events);
    }

    /// <summary>Unsuccessful exit codes stop the chain without starting subsequent dependencies.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(1603)]
    [InlineData(1641)]
    public void FailureStopsLaterInstallers(int code)
    {
        var calls = 0;
        var runner = new PrerequisiteRunner(false, _ => false, _ =>
        {
            calls++;
            return code;
        });
        var error = Assert.Throws<IOException>(() => runner.Run([Package("One"), Package("Two")], _ => false));
        Assert.Contains("Package One", error.Message);
        Assert.Contains(code.ToString(), error.Message);
        Assert.Equal(1, calls);
    }

    /// <summary>Cancellation while a child exits prevents the next child and the product install.</summary>
    [Fact]
    public void CancellationStopsBeforeAnotherInstaller()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var runner = new PrerequisiteRunner(false, _ => false, _ =>
        {
            calls++;
            cancellation.Cancel();
            return 0;
        });
        Assert.Throws<OperationCanceledException>(() =>
            runner.Run([Package("One"), Package("Two")], _ => false, cancellation.Token));
        Assert.Equal(1, calls);
    }

    /// <summary>The elevation channel accepts an admin-only declaration ID, never a path or arguments.</summary>
    [Fact]
    public void RejectsUnknownAndNonAdminOperations()
    {
        var items = new[] { Package("Admin", true), Package("Local") };
        var runner = new PrerequisiteRunner(true, _ => false, _ => throw new InvalidOperationException());
        Assert.Throws<InvalidDataException>(() => runner.RunElevated(items, "Admin.exe"));
        Assert.Throws<InvalidDataException>(() => runner.RunElevated(items, "Local"));
        Assert.Throws<InvalidDataException>(() => runner.RunElevated(items, "Admin --unsafe"));
        var original = new PrerequisiteRunner(false, _ => false, _ => throw new InvalidOperationException());
        Assert.Throws<UnauthorizedAccessException>(() => original.RunElevated(items, "Admin"));
    }

    /// <summary>Machine detection is repeated at elevation. HKCU belongs to the original caller.</summary>
    [Fact]
    public void RechecksOnlyMachineStateAfterElevation()
    {
        var calls = 0;
        var runner = new PrerequisiteRunner(true, _ => true, _ =>
        {
            calls++;
            return 3010;
        });
        Assert.False(runner.RunElevated([Package("Machine", true)], "Machine"));
        Assert.True(runner.RunElevated([Package("User", true, "HKCU")], "User"));
        Assert.Equal(1, calls);
    }

    /// <summary>The operating system receives a direct executable and fixed arguments without shell expansion.</summary>
    [Fact]
    public void QuotesMsiArgumentsAndForwardsOnlyFixedExeArguments()
    {
        var stage = Path.Combine(Path.GetTempPath(), "package directory");
        var system = Path.Combine(Path.GetTempPath(), "system directory");
        var item = Package("Runtime");
        item.Values["Arguments"] = "--silent \"argument value\"";
        var exe = PrerequisiteRunner.StartInfo(item, stage, system);
        Assert.Equal(Path.Combine(stage, "Runtime.exe"), exe.FileName);
        Assert.Equal(stage, exe.WorkingDirectory);
        Assert.Equal(item.Get("Arguments"), exe.Arguments);
        Assert.False(exe.UseShellExecute);
        item.Values["Source"] = "Installer.MSI";
        Assert.Throws<InvalidDataException>(() => PrerequisiteRunner.StartInfo(item, stage, system));
        item.Values.Remove("Arguments");
        var msi = PrerequisiteRunner.StartInfo(item, stage, system);
        Assert.Equal(Path.Combine(system, "msiexec.exe"), msi.FileName);
        Assert.Equal(["/i", Path.Combine(stage, "Installer.MSI"), "/qn", "/norestart"], msi.ArgumentList);
        Assert.False(msi.UseShellExecute);
        item.Values["Source"] = "../outside.exe";
        Assert.Throws<InvalidDataException>(() => PrerequisiteRunner.StartInfo(item, stage, system));
    }

    /// <summary>Version checks compare numbers and treat absent trailing components as zero.</summary>
    [Theory]
    [InlineData("1.2", "1.2.0.0", true)]
    [InlineData("1.2.0", "1.2.0.1", false)]
    [InlineData("1.12.3", "1.2.9", true)]
    [InlineData("v14.42.123.0", "14.42", true)]
    [InlineData("1.0-beta", "1.0", false)]
    [InlineData("", "1.0", false)]
    [InlineData(null, "1.0", false)]
    public void ComparesVersionsNumerically(string? detected, string minimum, bool expected)
    {
        Assert.Equal(expected, PrerequisiteRunner.MeetsMinimum(detected, minimum));
    }

    /// <summary>Windows registry detection reads the 64-bit user view without changing registered data.</summary>
    [Fact]
    public void DetectsWindowsRegistryKeyValueAndMinimumVersion()
    {
        if (OperatingSystem.IsWindows())
        {
            VerifyRegistry();
        }
    }

    [SupportedOSPlatform("windows")]
    private static void VerifyRegistry()
    {
        var item = Package("Runtime", hive: "HKCU");
        var path = $@"Software\NanoPrerequisiteTest-{Guid.NewGuid():N}";
        item.Values["DetectKey"] = path;
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        try
        {
            Assert.False(WindowsPrerequisites.Detected(item));
            using var key = root.CreateSubKey(path);
            Assert.True(WindowsPrerequisites.Detected(item));
            item.Values["DetectValue"] = "Version";
            Assert.False(WindowsPrerequisites.Detected(item));
            key.SetValue("Version", "");
            Assert.True(WindowsPrerequisites.Detected(item));
            item.Values["MinVersion"] = "1.4.0";
            Assert.False(WindowsPrerequisites.Detected(item));
            key.SetValue("Version", "1.4");
            Assert.True(WindowsPrerequisites.Detected(item));
            item.Values.Clear();
            item.Values["Source"] = "Example.exe";
            Assert.False(WindowsPrerequisites.Detected(item));
        }
        finally
        {
            root.DeleteSubKeyTree(path, false);
        }
    }
}
