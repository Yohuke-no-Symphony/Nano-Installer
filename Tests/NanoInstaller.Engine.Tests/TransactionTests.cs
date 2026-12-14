using NanoInstaller.Core;

namespace NanoInstaller.Engine.Tests;

public sealed class TransactionTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath(), $"Nano Test 安装 {Guid.NewGuid():N}")).FullName;
    private readonly MemoryPlatform platform = new();
    private readonly InstallPlan plan = new()
    {
        Setup = new() { ["Id"] = "Example", ["Name"] = "Demo", ["Version"] = "1.0", ["EntryPoint"] = "App.exe" },
        Upgrade = new() { ["Legacy"] = "NSIS" }
    };

    private string Target => Path.Combine(root, "Application");
    private string FileAt(string path) => Path.Combine(Target, path);
    private string Read(string path) => File.ReadAllText(FileAt(path));

    private void Install(string contents, CancellationToken token = default, bool allUsers = false)
    {
        List<PackageFile> files = [new("App.exe", 1, ""), new("Uninstall.exe", 1, "")];
        if (contents == "old")
        {
            files.Add(new("obsolete.exe", 1, ""));
        }
        new InstallationEngine(platform).Install(plan, files, new(Target, allUsers, true),
            (directory, _, _) =>
            {
                foreach (var file in files)
                {
                    File.WriteAllText(Path.Combine(directory, file.Path), contents);
                }
            }, cancellationToken: token);
    }

    [Fact]
    public void ReplacesOnlyOwnedFilesAndPreservesPersonalDataEvenOnUninstall()
    {
        Install("old");
        File.WriteAllText(FileAt("personal.txt"), "mine");
        Install("new");
        Assert.Equal("new", Read("App.exe"));
        Assert.False(File.Exists(FileAt("obsolete.exe")));
        new InstallationEngine(platform).Uninstall(Target, false);
        Assert.Equal("mine", Read("personal.txt"));
        Assert.Single(Directory.GetFileSystemEntries(Target));
        Assert.Null(platform.Location);
    }

    [Fact]
    public void FailedRegistrationRestoresPreviousFilesAndPlatformState()
    {
        Install("old");
        platform.FailApply = true;
        Assert.Throws<IOException>(() => Install("new"));
        Assert.Equal("old", Read("App.exe"));
        Assert.Equal("old", Read("obsolete.exe"));
        Assert.Equal(1, platform.Restores);
        Assert.Equal(Target, platform.Location);
        Assert.False(Directory.Exists(FileAt(".nano-transaction")));
    }

    [Fact]
    public void CancellationDuringCommitRollsBack()
    {
        Install("old");
        using var source = new CancellationTokenSource();
        platform.BeforeApply = source.Cancel;
        Assert.Throws<OperationCanceledException>(() => Install("new", source.Token));
        Assert.Equal("old", Read("App.exe"));
    }

    [Fact]
    public void MigrationRecoversLegacyFilesOnFailure()
    {
        Directory.CreateDirectory(Target);
        platform.Location = Target;
        File.WriteAllText(FileAt("install-state.ini"), "[Install]\nMode=CurrentUser\nDesktopShortcut=1");
        foreach (var name in new[] { "obsolete.exe", "Uninstall.exe", "App.exe", "user.txt" })
        {
            File.WriteAllText(FileAt(name), "old");
        }
        platform.FailApply = true;
        Assert.Throws<IOException>(() => Install("new"));
        Assert.Equal("old", Read("obsolete.exe"));
        Assert.Equal("old", Read("Uninstall.exe"));
        platform.FailApply = false;
        Install("new");
        Assert.Equal("old", Read("user.txt"));
        Assert.False(File.Exists(FileAt("obsolete.exe")));
    }

    [Fact]
    public void RejectsScopeChangeAndUnownedFiles()
    {
        Directory.CreateDirectory(Target);
        File.WriteAllText(FileAt("App.exe"), "mine");
        Assert.Throws<IOException>(() => Install("new"));
        Assert.Equal("mine", Read("App.exe"));
        File.Delete(FileAt("App.exe"));
        Install("old");
        Assert.Throws<InvalidDataException>(() => Install("new", allUsers: true));
        Assert.Equal("old", Read("App.exe"));
    }

    [Fact]
    public void RejectsDirectoryLinksInOwnedPaths()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        Directory.CreateSymbolicLink(Target, root);
        Assert.Throws<InvalidDataException>(() => Install("new"));
        Assert.False(File.Exists(Path.Combine(root, "App.exe")));
    }

    [Fact]
    public void InterruptedRollbackIsRecoveredBeforeTheNextInstall()
    {
        Install("old");
        platform.FailApply = true;
        platform.FailRestore = true;
        Assert.Throws<IOException>(() => Install("new"));
        Assert.True(File.Exists(FileAt(".nano-transaction/change.json")));
        platform.FailApply = false;
        platform.FailRestore = false;
        Install("new");
        Assert.Equal(1, platform.Restores);
        Assert.Equal("new", Read("App.exe"));
        Assert.False(Directory.Exists(FileAt(".nano-transaction")));
    }

    [Fact]
    public void DowngradeIsRejectedBeforeRemovingTheOldVersion()
    {
        plan.Setup["FileVersion"] = "1.0.0.5";
        Install("old");
        plan.Setup["FileVersion"] = "1.0.0.3";
        Assert.Throws<InvalidDataException>(() => Install("new"));
        Assert.Equal("old", Read("App.exe"));
    }

    [Fact]
    public void FailedUninstallRestoresTheInstalledProduct()
    {
        Install("old");
        platform.FailApply = true;
        Assert.Throws<IOException>(() => new InstallationEngine(platform).Uninstall(Target, false));
        Assert.Equal("old", Read("App.exe"));
        Assert.Equal(Target, platform.Location);
        Assert.True(File.Exists(FileAt(InstallPaths.RECEIPT)));
    }

    [Fact]
    public void StagingFailureLeavesThePreviousInstallationUntouched()
    {
        Install("old");
        Assert.Throws<InvalidDataException>(() => new InstallationEngine(platform).Install(plan,
            [new("App.exe", 1, ""), new("Uninstall.exe", 1, "")],
            new(Target, false, false), (_, _, _) => throw new InvalidDataException("Checksum mismatch.")));
        Assert.Equal("old", Read("App.exe"));
        Assert.Equal(0, platform.Restores);
        Assert.False(Directory.Exists(FileAt(InstallPaths.WORKSPACE)));
    }

    [Fact]
    public void LockedExecutablePreventsAnyModification()
    {
        Install("old");
        using (File.Open(FileAt("App.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => Install("new"));
        }
        Assert.Equal("old", Read("App.exe"));
        Assert.Equal(0, platform.Restores);
    }

    [Fact]
    public void InvalidJournalCannotRemoveAnUnrelatedFile()
    {
        Install("old");
        platform.FailApply = true;
        platform.FailRestore = true;
        Assert.Throws<IOException>(() => Install("new"));
        var journal = FileAt(".nano-transaction/change.json");
        var change = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(journal), EngineJson.Default.InstallChange)!;
        var altered = change with { Originals = ["personal.txt"] };
        File.WriteAllText(journal, System.Text.Json.JsonSerializer.Serialize(altered, EngineJson.Default.InstallChange));
        File.WriteAllText(FileAt("personal.txt"), "mine");
        Assert.Throws<InvalidDataException>(() => Install("new"));
        Assert.Equal("mine", Read("personal.txt"));
        Assert.True(File.Exists(journal));
    }

    [Fact]
    public void ReceiptRetainsCaseInsensitiveFieldsAndCanonicalDigestAcrossReads()
    {
        plan.Registry.Add(new("Key", new(StringComparer.OrdinalIgnoreCase)
        {
            ["key"] = @"Software\Tests\Example",
            ["VALUE"] = "Example",
            ["Name"] = "Display"
        }));
        Install("old");
        var original = File.ReadAllBytes(FileAt(InstallPaths.RECEIPT));
        var record = InstallationState.Read(Target)!;
        Assert.Equal("Example", record.Registry[0].Get("Value"));
        Assert.Equal(original, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(record, EngineJson.Default.InstallRecord));
    }

    [Fact]
    public void DetectsUnicodeLegacyStateAndTreatsAMissingDesktopMarkerAsUnowned()
    {
        Directory.CreateDirectory(Target);
        File.WriteAllText(FileAt(InstallPaths.LEGACY), "[Install]\r\nMode=AllUsers\r\nLanguage=2052", System.Text.Encoding.Unicode);
        File.WriteAllText(FileAt(InstallPaths.UNINSTALLER), "legacy");
        var state = LegacyInstallation.Detect(Target, true);
        Assert.NotNull(state);
        Assert.False(state.DesktopShortcut);
        Assert.Equal("2052", state.Language);
        Assert.Throws<InvalidDataException>(() => LegacyInstallation.Detect(Target, false));
    }

    [Fact]
    public void PreservesPreExistingEmptyDirectoriesAfterUpgradeAndRemoval()
    {
        Directory.CreateDirectory(FileAt("personal"));
        plan.Directories.Add(new("Mine", new() { ["Path"] = "personal" }));
        plan.Directories.Add(new("Owned", new() { ["Path"] = "application" }));
        Install("old");
        Install("new");
        new InstallationEngine(platform).Uninstall(Target, false);
        Assert.True(Directory.Exists(FileAt("personal")));
        Assert.False(Directory.Exists(FileAt("application")));
    }

    public void Dispose()
    {
        Directory.Delete(root, true);
    }
}
