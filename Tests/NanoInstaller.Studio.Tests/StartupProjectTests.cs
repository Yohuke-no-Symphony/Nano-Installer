using NanoInstaller.Compiler;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio.Tests;

/// <summary>Verifies safe project creation and local history using isolated folders.</summary>
public sealed class StartupProjectTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("Nano Studio 欢迎 ");
    private string Settings => Path.Combine(root.FullName, "Settings");
    private NewProjectRequest Project => new("Quartz 编辑器", "Quartz.Test", "bin/Editor.exe", Path.Combine(root.FullName, "Projects"));

    /// <summary>A created project retains the build variables and has no stale template identity.</summary>
    [Fact]
    public async Task CreatesAUsableProjectWithoutRequiringAPayload()
    {
        var path = await Project.CreateAsync();
        Assert.Equal(Path.Combine(Project.Location, "Quartz.Test.nsiw"), path);
        var source = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var script = ScriptDocument.Parse(source);
        var plan = ProjectCompiler.Compile(path, scanFiles: false).Plan;
        Assert.Equal("Quartz.Test", plan.Get("Id"));
        Assert.Equal(Project.Name, plan.Get("Name"));
        Assert.Equal("bin/Editor.exe", plan.Get("EntryPoint"));
        Assert.Equal("bin/Editor.exe", script.Get("Files.Application", "Required"));
        Assert.Equal("build:path:payload", script.Get("Variables", "Payload"));
        Assert.Equal("Quartz.Test", plan.Upgrade["RegistryId"]);
        Assert.Equal("Quartz.Test-1.0.0-win-x64-setup.exe", plan.Output["FileName"]);
        Assert.Contains("${ProductVersion}", source);
        Assert.DoesNotContain("My App", source);
        Assert.DoesNotContain("MyApp", source);
        Assert.Single(Directory.GetFileSystemEntries(Project.Location));
    }

    /// <summary>Payload and project paths may differ, and the script remains relocatable.</summary>
    [Fact]
    public async Task UsesRelativeApplicationFolderAndCustomPublisher()
    {
        var payload = root.CreateSubdirectory("publish win");
        var entry = Path.Combine(payload.CreateSubdirectory("bin").FullName, "Editor.exe");
        await File.WriteAllTextAsync(entry, "file", TestContext.Current.CancellationToken);
        var request = Project with { Payload = payload.FullName, Publisher = "Studio Team" };
        var path = await request.CreateAsync();
        var result = ProjectCompiler.Compile(path);
        Assert.Equal("Studio Team", result.Plan.Get("Publisher"));
        Assert.Equal("bin/Editor.exe", Assert.Single(result.Files).TargetPath);
        Assert.DoesNotContain(root.FullName, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    /// <summary>Another project cannot be replaced by creating a project with the same ID.</summary>
    [Fact]
    public async Task ConflictsAndInvalidIdentifiersNeverOverwriteAnExistingProject()
    {
        var file = await Project.CreateAsync();
        var original = File.ReadAllBytes(file);
        await Assert.ThrowsAsync<IOException>(() => (Project with { Name = "Replacement" }).CreateAsync());
        Assert.Equal(original, File.ReadAllBytes(file));
        await Assert.ThrowsAsync<ArgumentException>(() => (Project with { Id = "../Escape" }).CreateAsync());
        Assert.False(File.Exists(Path.Combine(root.FullName, "Escape.nsiw")));
        Assert.Single(Directory.GetFileSystemEntries(Project.Location));
    }

    /// <summary>Recent paths survive restarts, de-duplicate, retain unavailable entries and remove only records.</summary>
    [Fact]
    public async Task HistoryOrdersAndRemovesWithoutDeletingFiles()
    {
        var file = await Project.CreateAsync();
        var other = Path.Combine(Project.Location, "Missing.nsiw");
        var store = new RecentProjectStore(Settings);
        Assert.False(Directory.Exists(Settings));
        store.Remember(file);
        store.Remember(other);
        store.Remember(Path.Combine(Project.Location, ".", Path.GetFileName(file)));
        var reopened = new RecentProjectStore(Settings);
        Assert.Equal([file, other], reopened.Entries.Select(item => item.Path));
        reopened.Remove(file);
        Assert.True(File.Exists(file));
        Assert.Equal(other, Assert.Single(new RecentProjectStore(Settings).Entries).Path);
        Assert.Empty(Directory.GetFiles(Settings, "*.tmp"));
    }

    /// <summary>Broken preference files do not prevent opening or recording a project.</summary>
    [Fact]
    public void RecoversFromCorruptHistoryAndBoundsTheList()
    {
        Directory.CreateDirectory(Settings);
        File.WriteAllText(Path.Combine(Settings, "recent-projects.json"), "[broken");
        var store = new RecentProjectStore(Settings);
        Assert.Empty(store.Entries);
        Assert.True(store.HasError);
        for (var index = 0; index < 23; index++)
        {
            store.Remember(Path.Combine(root.FullName, $"Sample{index}.nsiw"));
        }
        var reopened = new RecentProjectStore(Settings);
        Assert.False(reopened.HasError);
        Assert.Equal(20, reopened.Entries.Count);
        Assert.Equal("Sample22.nsiw", Path.GetFileName(reopened.Entries[0].Path));
    }

    /// <summary>A blocked settings directory only affects history persistence.</summary>
    [Fact]
    public void UnwritableHistoryKeepsTheInMemoryList()
    {
        File.WriteAllText(Settings, "occupied");
        var store = new RecentProjectStore(Settings);
        store.Remember(Path.Combine(root.FullName, "Sample.nsiw"));
        Assert.True(store.HasError);
        Assert.Single(store.Entries);
        Assert.Equal("occupied", File.ReadAllText(Settings));
    }

    /// <summary>Malformed and relative local history records cannot open arbitrary paths.</summary>
    [Fact]
    public void IgnoresMalformedOrNonProjectHistory()
    {
        Directory.CreateDirectory(Settings);
        var path = Path.Combine(Settings, "recent-projects.json");
        File.WriteAllText(path, """[null,{},{"Path":"../bad.nsiw"},{"Path":"/tmp/test.exe"}]""");
        var history = new RecentProjectStore(Settings);
        Assert.Empty(history.Entries);
        history.Remember("bad.nsiw");
        history.Remember(Path.Combine(root.FullName, "bad.ini"));
        Assert.Empty(history.Entries);
    }

    /// <inheritdoc />
    public void Dispose() => root.Delete(true);
}
