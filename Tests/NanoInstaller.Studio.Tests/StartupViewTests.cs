using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using NanoInstaller.Compiler;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the welcome screen and project dialog without native windows or user files.</summary>
public sealed class StartupViewTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("NanoStudio-Welcome-");

    /// <summary>Language changes, search and project availability are reflected in the current screen.</summary>
    [AvaloniaFact]
    public async Task WelcomeTracksLanguageAndProjectAvailability()
    {
        using var studio = new StudioViewModel(startEmpty: true) { Language = "en-US" };
        string? opened = null;
        var view = new WelcomeView(studio, root.FullName, path =>
        {
            opened = path;
            return Task.CompletedTask;
        });
        var window = new Window { Content = view, Width = 900, Height = 600 };
        try
        {
            window.Show();
            var model = Assert.IsType<WelcomeViewModel>(view.DataContext);
            var heading = view.FindControl<TextBlock>("RecentHeading")!;
            Assert.Equal("Recent projects", heading.Text);
            studio.Language = "zh-CN";
            Assert.Equal("最近工程", heading.Text);
            studio.Language = "ja-JP";
            Assert.Equal("最近のプロジェクト", heading.Text);
            var path = Path.Combine(root.FullName, "Alpha.nsiw");
            File.WriteAllText(path, "");
            view.Remember(path);
            view.Remember(Path.Combine(root.FullName, "Beta.nsiw"));
            var missing = model.Projects.First();
            Assert.True(missing.IsMissing);
            await missing.OpenCommand.ExecuteAsync(null);
            Assert.Null(opened);
            model.Search = "ALPHA";
            var found = Assert.Single(model.Projects);
            await found.OpenCommand.ExecuteAsync(null);
            Assert.Equal(path, opened);
            found.RemoveCommand.Execute(null);
            Assert.True(File.Exists(path));
            Assert.Empty(model.Projects);
            File.WriteAllText(missing.Path, "");
            view.Refresh();
            model.Search = "";
            Assert.False(Assert.Single(model.Projects).IsMissing);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Inferred fields stay editable and creation returns the exact new file path.</summary>
    [AvaloniaFact]
    public async Task DialogCreatesAProjectWithAnExplicitEntryPoint()
    {
        var owner = new Window();
        var dialog = new NewProjectDialog(new("zh-CN"), root.FullName);
        try
        {
            owner.Show();
            var result = dialog.ShowDialog<string?>(owner);
            var model = Assert.IsType<NewProjectViewModel>(dialog.DataContext);
            model.Name = "Quartz Pro";
            Assert.Equal("QuartzPro", model.Id);
            Assert.Equal("QuartzPro.exe", model.EntryPoint);
            model.EntryPoint = "bin/Editor.exe";
            model.Id = "Quartz";
            model.Name = "Quartz 剪辑";
            Assert.Equal("Quartz", model.Id);
            Assert.Equal("bin/Editor.exe", model.EntryPoint);
            await model.CreateCommand.ExecuteAsync(null);
            Assert.True(result.IsCompleted, model.Error);
            Assert.Equal(Path.Combine(root.FullName, "Quartz.nsiw"), await result);
            Assert.True(File.Exists(model.ProjectPath));
        }
        finally
        {
            dialog.Close();
            owner.Close();
        }
    }

    /// <summary>Thumbnails use the actual wizard, and selecting a different layout changes the created project.</summary>
    [AvaloniaFact]
    public async Task TemplatePickerCreatesSelectedLayout()
    {
        var owner = new Window();
        var dialog = new NewProjectDialog(new("en-US"), root.FullName);
        try
        {
            owner.Show();
            var result = dialog.ShowDialog<string?>(owner);
            var model = Assert.IsType<NewProjectViewModel>(dialog.DataContext);
            dialog.UpdateLayout();
            var thumbnail = dialog.GetVisualDescendants().OfType<TemplateThumbnail>().First();
            for (var attempt = 0; attempt < 100 && thumbnail.Content == null; attempt++)
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
            var preview = Assert.IsType<Viewbox>(thumbnail.Content);
            Assert.IsType<WizardView>(preview.Child);
            var list = dialog.GetVisualDescendants().OfType<ListBox>().First();
            var heading = dialog.GetVisualDescendants().OfType<TextBlock>().First(item => item.Text == model.Labels.Studio.Template);
            Assert.True(list.Bounds.Top >= heading.Bounds.Bottom);
            Assert.True(list.Bounds.Bottom <= dialog.ClientSize.Height);
            list.SelectedItem = model.Templates.Single(item => item.Path.EndsWith("Quick.nsiw", StringComparison.Ordinal));
            model.Name = "Quartz";
            await model.CreateCommand.ExecuteAsync(null);
            Assert.True(result.IsCompleted, model.Error);
            var plan = ProjectCompiler.Compile((await result)!, scanFiles: false).Plan;
            Assert.Single(plan.Pages);
            Assert.Contains("LayoutAdvanced", plan.Variables.Keys);
        }
        finally
        {
            dialog.Close();
            owner.Close();
        }
    }

    /// <summary>Conflicts are recoverable in the dialog and leave existing content untouched.</summary>
    [Fact]
    public async Task ConflictLeavesTheDialogAvailableToRetry()
    {
        var model = new NewProjectViewModel(new("en-US"), root.FullName) { Name = "Quartz" };
        File.WriteAllText(model.ProjectPath, "saved");
        await model.CreateCommand.ExecuteAsync(null);
        Assert.NotEmpty(model.Error);
        Assert.True(model.CreateCommand.CanExecute(null));
        Assert.Equal("saved", File.ReadAllText(model.ProjectPath));
        model.Id = "Quartz2";
        await model.CreateCommand.ExecuteAsync(null);
        Assert.Empty(model.Error);
        Assert.True(File.Exists(model.ProjectPath));
    }

    /// <summary>Picking an executable keeps the selected root, without adding the project to its own payload.</summary>
    [Fact]
    public async Task BrowseKeepsNestedExecutableRelativeToPayload()
    {
        var entry = Path.Combine(root.CreateSubdirectory("bin").FullName, "Widget.exe");
        File.WriteAllText(entry, "file");
        var model = new NewProjectViewModel(new("en-US"), root.FullName)
        {
            PickPath = (_, executable) => Task.FromResult<string?>(executable ? entry : root.FullName)
        };
        await model.BrowseCommand.ExecuteAsync(nameof(model.Payload));
        await model.BrowseCommand.ExecuteAsync(nameof(model.EntryPoint));
        Assert.Equal("Widget", model.Name);
        Assert.Equal("bin/Widget.exe", model.EntryPoint);
        Assert.Equal(root.FullName, model.Payload);
        await model.CreateCommand.ExecuteAsync(null);
        Assert.Empty(model.Error);
        var input = ProjectCompiler.Compile(model.ProjectPath);
        Assert.Equal("bin/Widget.exe", Assert.Single(input.Files).TargetPath);
    }

    /// <inheritdoc />
    public void Dispose() => root.Delete(true);
}
