using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the integrated title bar, project transitions and user preferences.</summary>
public sealed class StudioShellTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("nano-workspace-");

    /// <summary>A cancelled New command leaves no project, and the next invocation creates one real script.</summary>
    [AvaloniaFact]
    public async Task MenuNewUsesDialogAndHistoryOnlyRecordsSuccessfulChanges()
    {
        var window = new StudioWindow(root.FullName);
        var model = Assert.IsType<StudioViewModel>(window.DataContext);
        try
        {
            window.Show();
            var bar = window.FindControl<StudioTitleBar>("TitleBar")!;
            var create = bar.FindControl<MenuItem>("NewProject")!;
            Assert.Same(model.NewCommand, create.Command);
            create.Command!.Execute(null);
            var first = Assert.IsType<NewProjectDialog>(Assert.Single(window.OwnedWindows));
            first.Close();
            await model.NewCommand.ExecutionTask!;
            Assert.False(model.HasProject);
            Assert.Empty(root.GetFiles("*.nsiw"));
            var creating = model.NewCommand.ExecuteAsync(null);
            var dialog = Assert.IsType<NewProjectDialog>(Assert.Single(window.OwnedWindows));
            var request = Assert.IsType<NewProjectViewModel>(dialog.DataContext);
            request.Location = root.FullName;
            request.Name = "Quartz";
            await request.CreateCommand.ExecuteAsync(null);
            Assert.Empty(request.Error);
            await creating;
            Assert.Empty(model.Alert);
            Assert.Equal(request.ProjectPath, model.ProjectPath);
            Assert.True(model.HasProject);
            Assert.False(model.Dirty);
            Assert.Single(window.GetVisualDescendants().OfType<StudioDockHost>());
            await window.LoadProjectAsync(Path.Combine(root.FullName, "Missing.nsiw"));
            Assert.True(model.HasAlert);
            Assert.Equal(request.ProjectPath, model.ProjectPath);
            await model.CloseProjectCommand.ExecuteAsync(null);
            var welcome = Assert.Single(window.GetVisualDescendants().OfType<WelcomeView>());
            var history = Assert.IsType<WelcomeViewModel>(welcome.DataContext);
            var recent = Assert.Single(history.Projects);
            Assert.Equal(request.ProjectPath, recent.Path);
            await recent.OpenCommand.ExecuteAsync(null);
            Assert.True(model.HasProject, model.Alert);
            Assert.Equal(request.ProjectPath, model.ProjectPath);
            Assert.Equal("Quartz", model.Product);
        }
        finally
        {
            Cleanup(window, model);
        }
    }

    /// <summary>Switching documents is cancellable before the current file is replaced.</summary>
    [AvaloniaFact]
    public async Task CancelledSwitchRetainsEditsAndSaveBeforeClosingPersistsThem()
    {
        var window = new StudioWindow(root.FullName);
        var model = Assert.IsType<StudioViewModel>(window.DataContext);
        try
        {
            window.Show();
            var file = await new NewProjectRequest("Demo", "Demo", "Demo.exe", root.FullName).CreateAsync();
            await window.LoadProjectAsync(file);
            var original = model.Source;
            model.Source = original + "\n; unsaved\n";
            var edited = model.Source;
            var switching = window.LoadProjectAsync(file);
            Assert.Single(window.OwnedWindows).Close(0);
            await switching;
            Assert.Equal(edited, model.Source);
            Assert.True(model.Dirty);
            Assert.Equal(original, File.ReadAllText(file));
            var leaving = model.CloseProjectCommand.ExecuteAsync(null);
            Assert.Single(window.OwnedWindows).Close(2);
            await leaving;
            Assert.False(model.HasProject);
            Assert.Equal(edited, File.ReadAllText(file));
        }
        finally
        {
            Cleanup(window, model);
        }
    }

    /// <summary>Settings are applied on Save, persist on restart and do not rewrite the open project.</summary>
    [AvaloniaFact]
    public async Task SettingsAndTitleMenuAffectStudioWithoutChangingPreview()
    {
        var window = new StudioWindow(root.FullName);
        var model = Assert.IsType<StudioViewModel>(window.DataContext);
        var application = Application.Current!;
        var previousTheme = application.RequestedThemeVariant;
        try
        {
            window.Show();
            var file = await new NewProjectRequest("Demo", "Demo", "Demo.exe", root.FullName).CreateAsync();
            await window.LoadProjectAsync(file);
            model.Mode = 1;
            model.PreviewMode = 1;
            var opening = model.SettingsCommand.ExecuteAsync(null);
            var dialog = Assert.IsType<SettingsDialog>(Assert.Single(window.OwnedWindows));
            var settings = Assert.IsType<SettingsViewModel>(dialog.DataContext);
            settings.LanguageIndex = 3;
            settings.ThemeIndex = 2;
            settings.Directory = root.FullName;
            settings.Split = true;
            settings.ApplyCommand.Execute(null);
            await opening;
            Assert.Equal("ja-JP", model.Language);
            Assert.Equal(ThemeVariant.Dark, application.RequestedThemeVariant);
            Assert.Equal(1, model.PreviewMode);
            Assert.True(model.Split);
            Assert.False(model.Dirty);
            model.ChooseThemeCommand.Execute("Light");
            Assert.Equal(ThemeVariant.Light, application.RequestedThemeVariant);
            Assert.Equal(1, model.PreviewMode);
            Assert.Equal("Light", model.CreatePreview()!.Plan.Theme["Mode"]);
            Assert.False(model.Dirty);
            var again = model.SettingsCommand.ExecuteAsync(null);
            var cancel = Assert.IsType<SettingsDialog>(Assert.Single(window.OwnedWindows));
            Assert.IsType<SettingsViewModel>(cancel.DataContext).ThemeIndex = 0;
            cancel.Close();
            await again;
            Assert.Equal(ThemeVariant.Light, application.RequestedThemeVariant);
            var restart = new StudioWindow(root.FullName);
            try
            {
                restart.Show();
                var restored = Assert.IsType<StudioViewModel>(restart.DataContext);
                Assert.Equal(model.Preferences, restored.Preferences);
                Assert.True(restored.LightTheme);
                Assert.Single(new RecentProjectStore(root.FullName).Entries);
            }
            finally
            {
                restart.Close();
            }
        }
        finally
        {
            Cleanup(window, model);
            application.RequestedThemeVariant = previousTheme;
        }
    }

    /// <summary>The caption remains centered and the toolbox adapts as the available width changes.</summary>
    [AvaloniaFact]
    public async Task ResizingKeepsTheCaptionBetweenMenuAndActions()
    {
        var window = new StudioWindow(root.FullName);
        var model = Assert.IsType<StudioViewModel>(window.DataContext);
        try
        {
            window.Show();
            window.UpdateLayout();
            var title = window.FindControl<StudioTitleBar>("TitleBar")!;
            var caption = title.FindControl<TextBlock>("CaptionText")!;
            var menu = title.FindControl<Menu>("MainMenu")!;
            var actions = title.FindControl<StackPanel>("Actions")!;
            Assert.InRange(Math.Abs(caption.TranslatePoint(new Rect(caption.Bounds.Size).Center, window)!.Value.X -
                window.Bounds.Width / 2), 0, 1);
            await window.LoadProjectAsync(await new NewProjectRequest("Quartz", "Quartz", "Quartz.exe", root.FullName).CreateAsync());
            Assert.Empty(model.Alert);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var pane = Assert.Single(window.GetVisualDescendants().OfType<ToolboxPane>());
            var grid = pane.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.UniformGrid>().Single();
            Assert.Equal(2, grid.Columns);
            model.Language = "ja-JP";
            window.Width = window.MinWidth;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(menu.TranslatePoint(new(menu.Bounds.Width, 0), window)!.Value.X <=
                caption.TranslatePoint(default, window)!.Value.X);
            Assert.True(caption.TranslatePoint(new(caption.Bounds.Width, 0), window)!.Value.X <=
                actions.TranslatePoint(default, window)!.Value.X);
            Assert.Equal(1, grid.Columns);
        }
        finally
        {
            Cleanup(window, model);
        }
    }

    private static void Cleanup(Window window, StudioViewModel model)
    {
        foreach (var dialog in window.OwnedWindows.ToArray())
        {
            dialog.Close();
        }
        model.ClearProject();
        window.Close();
    }

    /// <inheritdoc />
    public void Dispose() => root.Delete(true);
}
