using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;
using NanoInstaller.Core;
using NanoInstaller.Platform.Windows;

namespace NanoInstaller.Engine.Tests;

/// <summary>Exercises the shell inventory and isolated Windows registry transactions.</summary>
public sealed class FileAssociationTests
{
    private static readonly PackageFile[] files =
    [
        new("bin/Editor.exe", 1, ""),
        new("icons/Files.dll", 1, "", "Extras"),
        new("tools/Viewer.exe", 1, "", "Extras"),
        new("Uninstall.exe", 1, "")
    ];

    private static InstallPlan Project() => new()
    {
        Setup = new() { ["Id"] = "Example.Editor", ["Name"] = "Editor", ["EntryPoint"] = "bin/Editor.exe" },
        Components = [new("Extras", new())],
        FileAssociations =
        [
            new("Project", new() { ["Extension"] = ".project", ["Condition"] = "Scope == 'CurrentUser'" }),
            new("File", new()
            {
                ["Extension"] = ".file", ["Name"] = "Viewer document", ["Component"] = "Extras",
                ["Target"] = "tools/Viewer.exe", ["Icon"] = "icons/Files.dll", ["IconIndex"] = "2"
            })
        ]
    };

    /// <summary>Only the selected handler is recorded, quoted and added as a candidate.</summary>
    [Fact]
    public void ExpandsOwnedOpenWithEntriesAfterReceiptRoundTrip()
    {
        var plan = Project();
        var record = InstallSelection.Resolve(plan, files, new(@"C:\应用 程序", false, false));
        var serialized = JsonSerializer.Serialize(record, EngineJson.Default.InstallRecord);
        var restored = JsonSerializer.Deserialize(serialized, EngineJson.Default.InstallRecord)!;
        var selected = Assert.Single(restored.Actions);
        Assert.Equal("FileAssociation", selected.Get("Type"));
        Assert.False(plan.FileAssociations[0].Values.ContainsKey("Type"));
        var entries = FileAssociationRegistration.Entries(restored).ToArray();
        Assert.Equal(4, entries.Length);
        Assert.Contains((@"Software\Classes\.project\OpenWithProgids", "Example.Editor.Project", ""), entries);
        Assert.Contains((@"Software\Classes\Example.Editor.Project", "", "Editor"), entries);
        Assert.Contains((@"Software\Classes\Example.Editor.Project\DefaultIcon", "", "\"C:\\应用 程序\\bin\\Editor.exe\",0"), entries);
        Assert.Contains((@"Software\Classes\Example.Editor.Project\shell\open\command", "",
            "\"C:\\应用 程序\\bin\\Editor.exe\" \"%1\""), entries);
    }

    /// <summary>Handler and shortcut resources must both belong to the effective selection.</summary>
    [Fact]
    public void UsesCustomHandlerIconAndWorkingDirectory()
    {
        var plan = Project();
        plan.Shortcuts.Add(new("Link", new()
        {
            ["Name"] = "Viewer", ["Location"] = "StartMenu", ["Target"] = "tools/Viewer.exe",
            ["Icon"] = "icons/Files.dll", ["IconIndex"] = "1", ["WorkingDirectory"] = "bin"
        }));
        var record = InstallSelection.Resolve(plan, files, new(@"C:\App", true, false, Components: ["Extras"]));
        Assert.Equal("bin", Assert.Single(record.Shortcuts).Get("WorkingDirectory"));
        var entries = FileAssociationRegistration.Entries(record).ToArray();
        Assert.Equal(4, entries.Length);
        Assert.Contains((@"Software\Classes\Example.Editor.File", "", "Viewer document"), entries);
        Assert.Contains((@"Software\Classes\Example.Editor.File\DefaultIcon", "", "\"C:\\App\\icons\\Files.dll\",2"), entries);
        Assert.Contains((@"Software\Classes\Example.Editor.File\shell\open\command", "", "\"C:\\App\\tools\\Viewer.exe\" \"%1\""), entries);
    }

    /// <summary>Invalid or inactive shell inputs fail before installation starts.</summary>
    [Theory]
    [InlineData(true, "Target", "tools/Viewer.exe")]
    [InlineData(true, "Icon", "icons/Files.dll")]
    [InlineData(true, "Extension", ".demo\\shell")]
    [InlineData(true, "Extension", ".bad.name")]
    [InlineData(true, "IconIndex", "-1")]
    [InlineData(false, "Icon", "icons/Files.dll")]
    [InlineData(false, "WorkingDirectory", "tools")]
    [InlineData(false, "WorkingDirectory", "..")]
    [InlineData(false, "IconIndex", "2147483648")]
    public void RejectsInvalidReferences(bool association, string key, string value)
    {
        var plan = Project();
        var link = new PlanItem("Link", new() { ["Location"] = "StartMenu", ["Name"] = "Viewer" });
        plan.Shortcuts.Add(link);
        var item = association ? plan.FileAssociations[0] : link;
        item.Values[key] = value;
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, files, new(@"C:\App", false, false)));
    }

    /// <summary>The generic registry section cannot override a generated file association.</summary>
    [Fact]
    public void RejectsRegistryCollisionIgnoringCase()
    {
        var plan = Project();
        plan.Registry.Add(new("Override", new()
        {
            ["Key"] = @"Software\Classes\.PROJECT\OpenWithProgids", ["Name"] = "example.editor.project", ["Value"] = ""
        }));
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, files, new(@"C:\App", false, false)));
    }

    /// <summary>A shell command cannot contain a second Windows shell argument placeholder.</summary>
    [Fact]
    public void RejectsPlaceholderInTheHandlerPath()
    {
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(Project(), files, new(@"C:\%1\App", false, false)));
    }

    /// <summary>Protocol handlers use the same selected payload and fixed argument contract as file associations.</summary>
    [Fact]
    public void ExpandsSelectedUrlProtocol()
    {
        var plan = Project();
        plan.UrlProtocols.Add(new("Links", new()
        {
            ["Scheme"] = "Example-Editor", ["Name"] = "Editor links", ["Condition"] = "Scope == 'AllUsers'",
            ["Component"] = "Extras", ["Target"] = "tools/Viewer.exe", ["Icon"] = "icons/Files.dll", ["IconIndex"] = "3"
        }));
        var options = new InstallOptions(@"C:\My App", true, false);
        Assert.Empty(InstallSelection.Resolve(plan, files, options).Actions);
        var record = InstallSelection.Resolve(plan, files, options with { Components = ["Extras"] });
        var entries = FileAssociationRegistration.Entries(record).ToArray();
        Assert.Equal(8, entries.Length);
        Assert.Contains((@"Software\Classes\example-editor", "", "URL:Editor links"), entries);
        Assert.Contains((@"Software\Classes\example-editor", "URL Protocol", ""), entries);
        Assert.Contains((@"Software\Classes\example-editor\DefaultIcon", "", "\"C:\\My App\\icons\\Files.dll\",3"), entries);
        Assert.Contains((@"Software\Classes\example-editor\shell\open\command", "", "\"C:\\My App\\tools\\Viewer.exe\" \"%1\""), entries);
        var other = InstallSelection.Resolve(plan, files, options with { AllUsers = false, Components = ["Extras"] });
        Assert.DoesNotContain(other.Actions, item => item.Get("Type") == "UrlProtocol");
    }

    /// <summary>Setup independently checks scheme ownership, regardless of earlier project validation.</summary>
    [Theory]
    [InlineData("file")]
    [InlineData("ms-appx")]
    [InlineData("Example.Editor.Project")]
    [InlineData("app\\shell")]
    [InlineData("demo-links")]
    public void RejectsUnsafeProtocolOrConflictingRegistration(string scheme)
    {
        var plan = Project();
        plan.UrlProtocols.Add(new("Links", new() { ["Scheme"] = scheme }));
        plan.Registry.Add(new("Override", new() { ["Key"] = @"Software\Classes\DEMO-links", ["Name"] = "URL Protocol" }));
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, files, new(@"C:\App", false, false)));
    }

    /// <summary>Direct registry writes in a package cannot override a user's choice of protocol handler.</summary>
    [Fact]
    public void RejectsProtocolUserChoiceOverride()
    {
        var plan = Project();
        plan.UrlProtocols.Add(new("Links", new() { ["Scheme"] = "demo-links" }));
        plan.Registry.Add(new("Override", new()
        {
            ["Key"] = "Software/Microsoft/Windows/Shell/Associations/UrlAssociations/DEMO-links/UserChoice",
            ["Name"] = "ProgId", ["Value"] = "Demo.Test"
        }));
        Assert.Throws<InvalidDataException>(() => InstallSelection.Resolve(plan, files, new(@"C:\App", false, false)));
    }

    /// <summary>Windows rollback and removal respect shared extension keys and user-modified values.</summary>
    [Fact]
    public void RestoresChangesInsideAnIsolatedWindowsRegistryRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            VerifyRegistryTransaction();
        }
    }

    [SupportedOSPlatform("windows")]
    private static void VerifyRegistryTransaction()
    {
        var fixture = $@"Software\NanoAssociationTest-{Guid.NewGuid():N}";
        const string HANDLER = @"Software\Classes\Example.Editor.Project";
        const string EXTENSION = @"Software\Classes\.project";
        const string CANDIDATES = EXTENSION + @"\OpenWithProgids";
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(fixture);
            WindowsRegistration.Write(root, new(EXTENSION, "", "ExistingViewer"));
            WindowsRegistration.Write(root, new(CANDIDATES, "ExistingViewer", ""));
            var scheme = $"nano-test-{Guid.NewGuid():N}";
            var protocol = @"Software\Classes\" + scheme;
            var plan = Project();
            plan.UrlProtocols.Add(new("Link", new() { ["Scheme"] = scheme }));
            var record = InstallSelection.Resolve(plan, files, new(@"C:\App", false, false));
            var install = new InstallChange(record.Id, record.Directory, false, null, record, false, [], []);
            var registrations = new WindowsFileAssociations(install);
            var backup = new List<RegistryEntry>();
            WindowsRegistration.Write(root, new(protocol, "URL Protocol", ""));
            Assert.Throws<IOException>(() => registrations.Capture(root, []));
            root.DeleteSubKey(protocol);
            registrations.Capture(root, backup);
            registrations.Apply(root);
            Assert.Equal("Editor", WindowsRegistration.Read(root, HANDLER, "").Value);
            Assert.Equal("", WindowsRegistration.Read(root, CANDIDATES, "Example.Editor.Project").Value);
            Assert.Equal("", WindowsRegistration.Read(root, protocol, "URL Protocol").Value);
            registrations.Restore(root, [.. backup]);
            using (var removedProtocol = root.OpenSubKey(protocol))
            {
                Assert.Null(removedProtocol);
            }
            using (var removed = root.OpenSubKey(HANDLER))
            {
                Assert.Null(removed);
            }
            Assert.Null(WindowsRegistration.Read(root, CANDIDATES, "Example.Editor.Project").Value);
            Assert.Equal("", WindowsRegistration.Read(root, CANDIDATES, "ExistingViewer").Value);

            registrations.Apply(root);
            var remove = new WindowsFileAssociations(install with { Previous = record, Next = null });
            backup.Clear();
            remove.Capture(root, backup);
            remove.Apply(root);
            remove.Restore(root, [.. backup]);
            Assert.Equal("Editor", WindowsRegistration.Read(root, HANDLER, "").Value);
            Assert.Equal("URL:Editor", WindowsRegistration.Read(root, protocol, "").Value);
            var protocolCommand = protocol + @"\shell\open\command";
            WindowsRegistration.Write(root, new(protocolCommand, "", "User command"));
            var upgrade = new WindowsFileAssociations(install with { Previous = record });
            Assert.Throws<IOException>(() => upgrade.Capture(root, []));
            WindowsRegistration.Write(root, new(HANDLER, "", "Renamed"));
            remove.Apply(root);
            Assert.Equal("Renamed", WindowsRegistration.Read(root, HANDLER, "").Value);
            Assert.Equal("User command", WindowsRegistration.Read(root, protocolCommand, "").Value);
            Assert.Null(WindowsRegistration.Read(root, protocol, "URL Protocol").Value);
            Assert.Null(WindowsRegistration.Read(root, CANDIDATES, "Example.Editor.Project").Value);
            Assert.Equal("ExistingViewer", WindowsRegistration.Read(root, EXTENSION, "").Value);
            Assert.Equal("", WindowsRegistration.Read(root, CANDIDATES, "ExistingViewer").Value);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(fixture, throwOnMissingSubKey: false);
        }
    }
}
