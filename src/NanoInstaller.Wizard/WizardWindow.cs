using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace NanoInstaller.Wizard;

/// <summary>Hosts a compiled installer or a sandboxed preview of the same pages.</summary>
public sealed class WizardWindow : Window
{
    private readonly WizardViewModel model;
    private bool finished;

    /// <summary>Constructs the shared wizard and defers installation until the confirmation page.</summary>
    public WizardWindow(WizardRequest request, Func<WizardOptions, IProgress<WizardProgress>, CancellationToken, Task<WizardResult>> install)
    {
        model = new(request, install);
        model.CloseRequested += OnCloseRequested;
        model.BrowseRequested = BrowseAsync;
        Content = new WizardView(model);
        if (model.HasLayout)
        {
            var window = request.Plan.Window;
            var width = Dimension(window, "Width", 848);
            var height = Dimension(window, "Height", 568);
            MinWidth = Dimension(window, "MinWidth", Math.Min(720, width));
            MinHeight = Dimension(window, "MinHeight", Math.Min(500, height));
            Width = Math.Max(width, MinWidth);
            Height = Math.Max(height, MinHeight);
            CanResize = !bool.TryParse(window.GetValueOrDefault("CanResize", ""), out var resize) || resize;
            model.PageChanged += UpdateTitle;
            UpdateTitle();
        }
        else
        {
            Width = 848;
            Height = 568;
            MinWidth = 720;
            MinHeight = 500;
            Title = model.Name;
        }
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        RequestedThemeVariant = model.Theme;
        var icon = model.HasLayout ? model.Image(request.Plan.Window.GetValueOrDefault("Icon", "")) : null;
        if ((icon ?? model.Logo) is { } bitmap)
        {
            Icon = new(bitmap);
        }
    }

    public bool LaunchApplicationOnClose => finished && !model.Request.IsPreview && Success && model.LaunchApplication;
    public bool Success => model.Success;
    public WizardOptions InstallOptions => model.Options;

    private static int Dimension(Dictionary<string, string> window, string name, int fallback)
    {
        return int.TryParse(window.GetValueOrDefault(name), out var value) && value > 0 ? value : fallback;
    }

    private void UpdateTitle()
    {
        Title = model.WindowTitle;
    }

    private void OnCloseRequested(bool complete)
    {
        finished = complete;
        Close();
    }

    private async Task<string?> BrowseAsync()
    {
        if (!StorageProvider.CanPickFolder)
        {
            return null;
        }
        var result = await StorageProvider.OpenFolderPickerAsync(new() { Title = model.Labels.Directory });
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (model.Busy)
        {
            e.Cancel = true;
            model.Cancel();
        }
        base.OnClosing(e);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        model.CloseRequested -= OnCloseRequested;
        model.PageChanged -= UpdateTitle;
        model.BrowseRequested = null;
        ((WizardView)Content!).Dispose();
        base.OnClosed(e);
    }
}
