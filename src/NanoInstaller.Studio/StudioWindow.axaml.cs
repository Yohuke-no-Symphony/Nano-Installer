using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

/// <summary>Hosts configuration, visual design and DSL editing for one installer document.</summary>
public sealed partial class StudioWindow : Window
{
    private static readonly FilePickerFileType projectType = new("Nano Installer") { Patterns = ["*.nsiw"] };
    private readonly StudioViewModel model;
    private readonly string settingsDirectory;
    private readonly StudioSettingsStore settings;
    private readonly WelcomeView welcome;
    private readonly ContentControl host;
    private readonly StudioChrome chrome;
    private StudioDockHost? dock;
    private EditorPane? editor;
    private bool switching;
    private bool closing;
    private bool allowClose;

    /// <summary>Starts Studio with the current user's preferences and project history.</summary>
    public StudioWindow() : this(StudioSettingsStore.LocalDirectory)
    {
    }

    internal StudioWindow(string settingsDirectory)
    {
        this.settingsDirectory = settingsDirectory;
        settings = new(settingsDirectory);
        AvaloniaXamlLoader.Load(this);
        model = new(startEmpty: true)
        {
            OpenAction = () => SwitchAsync(OpenAsync),
            NewAction = () => SwitchAsync(NewAsync),
            CloseProjectAction = () => SwitchAsync(ReturnHomeAsync),
            SaveAction = SaveAsync,
            SaveTemplateAction = SaveTemplateAsync,
            PickInput = InputAsync,
            PickOutput = OutputAsync,
            SettingsAction = SettingsAsync,
            ChooseThemeAction = ChooseTheme,
            SaveSnapPreferences = SaveSettings,
            PanelAction = id => dock?.ShowPanel(id),
            ResetLayoutAction = () => dock?.ResetLayout(),
            QuitAction = Close
        };
        DataContext = model;
        ApplySettings(settings.Load(), false);
        foreach (var diagnostic in model.Labels.Catalog.Diagnostics)
        {
            System.Diagnostics.Trace.TraceWarning(diagnostic);
        }
        model.Preview += ShowPreview;
        chrome = new(this, this.FindControl<StudioTitleBar>("TitleBar")!);
        host = this.FindControl<ContentControl>("WorkspaceHost")!;
        welcome = new(model, settingsDirectory, LoadProjectAsync);
        host.Content = welcome;
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
    }

    private string TemplateDirectory => Path.Combine(settingsDirectory, "templates");

    private async Task SaveTemplateAsync()
    {
        var form = new SaveTemplateViewModel(model.Labels, new(TemplateDirectory), model.Source, model.DirectoryPath)
        {
            Name = model.Script?.Get("Setup", "Name") ?? ""
        };
        await new SaveTemplateDialog(form).ShowDialog(this);
    }

    private async Task SettingsAsync()
    {
        var dialog = new SettingsDialog(model.Labels, model.Preferences);
        if (await dialog.ShowDialog<StudioPreferences?>(this) is { } result)
        {
            ApplySettings(result, true);
        }
    }

    private void ChooseTheme(string theme) => ApplySettings(model.Preferences with { Theme = theme }, true);

    private void ApplySettings(StudioPreferences value, bool persist)
    {
        model.ApplyPreferences(value);
        FrameworkMenuResources.Apply(Application.Current!.Resources, model.Labels);
        Application.Current!.RequestedThemeVariant = model.Preferences.Variant;
        if (persist)
        {
            SaveSettings(model.Preferences);
        }
    }

    private void SaveSettings(StudioPreferences preferences)
    {
        try
        {
            settings.Save(preferences);
            model.Alert = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            model.Alert = model.Labels.Describe(error);
        }
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (model.Busy || switching || (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) == 0)
        {
            return;
        }
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        System.Windows.Input.ICommand? command = e.Key switch
        {
            Key.O => model.OpenCommand,
            Key.N => model.NewCommand,
            Key.OemComma => model.SettingsCommand,
            _ when !model.HasProject => null,
            Key.S => shift ? model.SaveAsCommand : model.SaveCommand,
            Key.W => model.CloseProjectCommand,
            Key.Z => shift ? model.RedoCommand : model.UndoCommand,
            Key.Y => model.RedoCommand,
            Key.B => model.BuildCommand,
            _ => null
        };
        if (command?.CanExecute(null) == true)
        {
            e.Handled = true;
            command.Execute(null);
        }
    }

    private async Task SwitchAsync(Func<Task> action)
    {
        if (switching || closing || !model.Idle || model.SaveCommand.IsRunning || model.SaveAsCommand.IsRunning)
        {
            return;
        }
        switching = true;
        model.Alert = "";
        var shell = (Control)Content!;
        shell.IsEnabled = false;
        try
        {
            if (await CanReplaceAsync())
            {
                await action();
            }
        }
        catch (Exception error)
        {
            model.Alert = model.Labels.Describe(error);
            welcome.Refresh();
        }
        finally
        {
            shell.IsEnabled = true;
            switching = false;
        }
    }

    private async Task NewAsync()
    {
        if (await NewProjectDialog.CreateAsync(this, model.Labels, model.Preferences.ProjectsDirectory, TemplateDirectory) is { } path)
        {
            await LoadCoreAsync(path);
        }
    }

    internal Task LoadProjectAsync(string path) => SwitchAsync(() => LoadCoreAsync(path));

    private async Task LoadCoreAsync(string path)
    {
        await model.LoadAsync(path);
        if (dock is null)
        {
            editor = new(model);
            dock = new(model, settingsDirectory, new Dictionary<string, Control>
            {
                ["Project"] = new ProjectPane { DataContext = model },
                ["Toolbox"] = new ToolboxPane { DataContext = model },
                ["Editor"] = editor,
                ["Inspector"] = new InspectorPane { DataContext = model },
                ["Output"] = new OutputPane { DataContext = model }
            });
            host.Content = dock;
        }
        else
        {
            dock.ShowPanel("Editor");
        }
        welcome.Remember(model.ProjectPath!);
    }

    private Task ReturnHomeAsync()
    {
        ReleaseWorkspace();
        model.ClearProject();
        welcome.Refresh();
        host.Content = welcome;
        return Task.CompletedTask;
    }

    private void ReleaseWorkspace()
    {
        dock?.Dispose();
        editor?.Dispose();
        dock = null;
        editor = null;
    }

    private async Task OpenAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [projectType], Title = model.Labels.Open });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
        {
            await LoadCoreAsync(path);
        }
    }

    private async Task<bool> SaveAsync(bool saveAs)
    {
        if (!model.CanUseProject)
        {
            return false;
        }
        try
        {
            var path = model.ProjectPath;
            if (saveAs || path is null)
            {
                var file = await StorageProvider.SaveFilePickerAsync(new()
                {
                    Title = model.Labels.Save,
                    DefaultExtension = "nsiw",
                    SuggestedFileName = Path.GetFileName(path) ?? "Setup.nsiw",
                    FileTypeChoices = [projectType]
                });
                path = file?.TryGetLocalPath();
            }
            if (path is null)
            {
                return false;
            }
            await model.WriteAsync(path);
            welcome.Remember(model.ProjectPath!);
            return !model.Dirty;
        }
        catch (Exception error)
        {
            model.Alert = model.Labels.Describe(error);
            return false;
        }
    }

    private async Task<string?> InputAsync(string group, string key, bool folder)
    {
        if (folder)
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = model.Labels.Open });
            return folders.FirstOrDefault()?.TryGetLocalPath();
        }
        var filter = (group, key) switch
        {
            ("Files" or "Pages", _) => FilePickerFileTypes.All,
            ("Prerequisites", "Source") => new FilePickerFileType("EXE, MSI") { Patterns = ["*.exe", "*.msi"] },
            ("Setup", "Icon") => new FilePickerFileType("ICO") { Patterns = ["*.ico"] },
            _ => new FilePickerFileType("PNG, JPG, WEBP, BMP") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"] }
        };
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = model.Labels.Open, FileTypeFilter = [filter] });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> OutputAsync()
    {
        var folder = await StorageProvider.OpenFolderPickerAsync(new() { Title = model.Labels.Directory });
        return folder.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<bool> CanReplaceAsync()
    {
        if (!model.Dirty)
        {
            return true;
        }
        var labels = model.Labels;
        var prompt = new Window
        {
            Width = 455,
            Height = 158,
            Title = "Nano Installer Studio",
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (label, action) in new[] { (labels.Discard, 1), (labels.Cancel, 0), (labels.Save, 2) })
        {
            var button = new Button { Content = label, IsDefault = action == 2, IsCancel = action == 0 };
            button.Click += (_, _) => prompt.Close(action);
            buttons.Children.Add(button);
        }
        prompt.Content = new StackPanel
        {
            Margin = new(20), Spacing = 26, Children =
            {
                new TextBlock { Text = labels.Unsaved, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                buttons
            }
        };
        var decision = await prompt.ShowDialog<int>(this);
        return decision == 1 || decision == 2 && await SaveAsync(false);
    }

    private async void ShowPreview(WizardRequest request)
    {
        try
        {
            var window = new WizardWindow(request, (_, _, _) => throw new InvalidOperationException());
            await window.ShowDialog(this);
        }
        catch (Exception error)
        {
            model.Alert = model.Labels.Describe(error);
        }
    }

    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (switching || model.SaveCommand.IsRunning || model.SaveAsCommand.IsRunning)
        {
            e.Cancel = true;
        }
        else if (model.Busy)
        {
            e.Cancel = true;
            model.CancelCommand.Execute(null);
        }
        else if (!allowClose && model.Dirty)
        {
            e.Cancel = true;
            if (!closing)
            {
                _ = ConfirmCloseAsync();
            }
        }
        base.OnClosing(e);
    }

    private async Task ConfirmCloseAsync()
    {
        closing = true;
        allowClose = await CanReplaceAsync();
        closing = false;
        if (allowClose)
        {
            Close();
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        model.Preview -= ShowPreview;
        ReleaseWorkspace();
        chrome.Dispose();
        model.Dispose();
        base.OnClosed(e);
    }
}
