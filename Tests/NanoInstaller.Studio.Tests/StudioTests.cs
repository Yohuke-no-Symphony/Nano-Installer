using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NanoInstaller.Wizard;
using Xunit;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises markup, bindings, editor navigation and shared preview rendering.</summary>
public sealed class StudioTests
{
    /// <summary>The designer and source pane share one document and one wizard renderer.</summary>
    [AvaloniaFact]
    public async Task SwitchModesAndRenderSharedWizardWithAddedControl()
    {
        var root = Directory.CreateTempSubdirectory("nano-modes-");
        var window = new StudioWindow(root.FullName);
        var model = Assert.IsType<StudioViewModel>(window.DataContext);
        try
        {
            window.Show();
            var path = Path.Combine(root.FullName, "Modes.nsiw");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "templates", "Legacy.nsiw"), path);
            await window.LoadProjectAsync(path);
            window.UpdateLayout();
            Assert.Contains("[Setup]", model.Source);
            Assert.Equal("Setup", model.Section);
            model.Mode = 1;
            model.Select("Pages.Welcome");
            model.AddControlAt("CheckBox", 20, 32);
            Assert.Equal("Controls.CheckBox1", model.Section);
            Assert.Equal("20", model.Script!.Get(model.Section, "X"));
            model.Split = true;
            await Task.Delay(250);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal("", model.Diagnostic);
            Assert.Single(window.GetVisualDescendants().OfType<WizardView>());
            Assert.Contains(window.GetVisualDescendants().OfType<CheckBox>(), box => box.Tag as string == "CheckBox1");
            model.Mode = 2;
            model.Select("Pages.Finish");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = window.GetVisualDescendants().OfType<SourceEditor>().Single();
            Assert.Equal(model.Source, editor.FindControl<TextBox>("Input")!.Text);
            model.UndoCommand.Execute(null);
            Assert.DoesNotContain("CheckBox1", model.Source);
        }
        finally
        {
            model.ClearProject();
            window.Close();
            root.Delete(true);
        }
    }

    /// <summary>Nested controls retain their parent and order across undo and source edits.</summary>
    [Fact]
    public void EditingAFormAndMovingControlsRoundTripsThroughSource()
    {
        using var model = new StudioViewModel();
        model.Fields.Single(field => field.Key == "Name").Value = "Workshop";
        Assert.Equal("Workshop", model.Product);
        model.AddControlAt("StackPanel", 4, 4);
        model.AddControlAt("Text", 0, 0, "StackPanel1");
        model.AddControlAt("Text", 0, 0, "StackPanel1");
        model.MoveBefore("Controls.Text2", "Controls.Text1");
        Assert.Equal("1", model.Script!.Get("Controls.Text2", "Order"));
        Assert.Equal("StackPanel1", model.Script.Get("Controls.Text2", "Parent"));
        Assert.NotNull(model.CreatePreview());
        model.Source = "[Setup";
        model.AddControlAt("Button", 8, 8);
        Assert.Equal("[Setup", model.Source);
        Assert.False(model.CanEdit);
        model.UndoCommand.Execute(null);
        Assert.True(model.CanEdit);
        Assert.Equal("Workshop", model.Product);
    }
    /// <summary>Source selection uses a relative path after saving and validates actual payload files.</summary>
    [Fact]
    public async Task SavedProjectResolvesPickedFilesFromItsOwnFolder()
    {
        using var model = new StudioViewModel();
        var folder = Directory.CreateTempSubdirectory("NanoInstallerStudioTests-");
        try
        {
            var project = Path.Combine(folder.FullName, "Example.nsiw");
            var application = Path.Combine(folder.FullName, "MyApp.exe");
            await File.WriteAllTextAsync(application, "test", TestContext.Current.CancellationToken);
            await model.WriteAsync(project);
            model.PickInput = (_, _, _) => Task.FromResult<string?>(application);
            model.Select("Files.Application");
            await model.Fields.Single(field => field.Key == "Source").BrowseFile.ExecuteAsync(null);
            Assert.Equal("MyApp.exe", model.Script!.Get("Files.Application", "Source"));
            await model.ValidateCommand.ExecuteAsync(null);
            Assert.Equal(model.Labels.Valid, model.Diagnostic);
            Assert.Contains("MyApp.exe", Assert.Single(model.Files));
            await model.WriteAsync(project);
            Assert.False(model.Dirty);
            await model.LoadAsync(project);
            Assert.Equal("MyApp.exe", model.Script!.Get("Files.Application", "Source"));
            Assert.Single(folder.GetFiles("*.nsiw"));
            Assert.Empty(folder.GetFiles("*.tmp"));
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
