using Avalonia.Headless.XUnit;
using Xunit;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks Studio preferences and the independent, non-editing preview override.</summary>
public sealed class PreferencesTests
{
    /// <summary>A fresh user profile must not put settings or history in the working directory.</summary>
    [Fact]
    public void StorageLocationIsAbsoluteBeforeFirstLaunch()
    {
        var path = StudioSettingsStore.LocalDirectory;
        Assert.True(Path.IsPathFullyQualified(path), path);
        Assert.EndsWith(Path.Combine("NanoInstaller", "Studio"), path, StringComparison.Ordinal);
    }

    /// <summary>Settings tolerate malformed local files and never create files when reading defaults.</summary>
    [Fact]
    public void ReadsDefaultsAndRoundTripsEditedPreferences()
    {
        var folder = Directory.CreateTempSubdirectory("nano-options-");
        try
        {
            var store = new StudioSettingsStore(folder.FullName);
            Assert.Equal(StudioPreferences.Default, store.Load());
            Assert.Empty(folder.GetFiles());
            var selected = new StudioPreferences("ja-JP", "Dark", folder.FullName, 1.15, true);
            store.Save(selected);
            Assert.Equal(selected, new StudioSettingsStore(folder.FullName).Load());
            var path = Assert.Single(folder.GetFiles());
            File.WriteAllText(path.FullName, "{");
            Assert.Equal(StudioPreferences.Default, store.Load());
            File.WriteAllText(path.FullName, """{"Language":"unknown","Theme":"bad","Zoom":-2,"ProjectsDirectory":".."}""");
            Assert.Equal(StudioPreferences.Default, store.Load());
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>The project controls output, independent of both window chrome and preview theme.</summary>
    [Fact]
    public void PreviewModeDoesNotModifyProjectOrHistory()
    {
        using var model = new StudioViewModel();
        var original = model.Source;
        model.ApplyPreferences(StudioPreferences.Default with { Theme = "Dark", Language = "ja-JP" });
        Assert.Equal("ja-JP", model.Language);
        Assert.Equal("Light", model.CreatePreview()!.Plan.Theme["Mode"]);
        model.PreviewMode = 2;
        Assert.Equal("Dark", model.CreatePreview()!.Plan.Theme["Mode"]);
        model.ApplyPreferences(StudioPreferences.Default with { Theme = "Light" });
        Assert.Equal("Dark", model.CreatePreview()!.Plan.Theme["Mode"]);
        model.PreviewMode = 1;
        Assert.Equal("Light", model.CreatePreview()!.Plan.Theme["Mode"]);
        Assert.False(model.Dirty);
        Assert.False(model.CanUndo);
        Assert.Equal(original, model.Source);
    }

    /// <summary>Loading a project resets transient controls while respecting persisted user defaults.</summary>
    [AvaloniaFact]
    public async Task StartingAndLeavingAProjectDoNotCreateATemplateFile()
    {
        var root = Directory.CreateTempSubdirectory("nano-shell-");
        var window = new StudioWindow(root.FullName);
        try
        {
            window.Show();
            var model = Assert.IsType<StudioViewModel>(window.DataContext);
            Assert.False(model.HasProject);
            Assert.Equal("", model.Source);
            Assert.False(model.CanEdit);
            Assert.Empty(root.GetFiles("*.nsiw"));
            var path = Path.Combine(root.FullName, "Demo.nsiw");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "templates", "Default.nsiw"), path);
            await window.LoadProjectAsync(path);
            Assert.True(model.HasProject);
            Assert.Equal(path, model.ProjectPath);
            model.PreviewMode = 2;
            await model.CloseProjectCommand.ExecuteAsync(null);
            Assert.False(model.HasProject);
            Assert.Equal(0, model.PreviewMode);
            Assert.Empty(model.Nodes);
            Assert.False(model.CanUndo);
            Assert.True(File.Exists(path));
        }
        finally
        {
            window.Close();
            root.Delete(true);
        }
    }
}
