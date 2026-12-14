using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace NanoInstaller.Wizard;

/// <summary>Shares the installer visuals between Studio's designer, preview and Setup.</summary>
public sealed partial class WizardView : UserControl, IDisposable
{
    private readonly WizardViewModel model;
    private readonly ContentControl? extension;
    private Action? updateControls;
    private string? renderedPage;
    private string? renderedLanguage;

    /// <summary>Creates an isolated design-time preview.</summary>
    public WizardView() : this(new(new(), new("", false, false, false), IsPreview: true), "Welcome")
    {
    }

    /// <summary>Creates a non-installing design surface for a selected page.</summary>
    public WizardView(WizardRequest request, string pageId) : this(request, pageId, null)
    {
    }

    /// <summary>Renders a selected page and execution state without invoking any installer actions.</summary>
    public WizardView(WizardRequest request, string pageId, string? designState)
        : this(DesignModel(request, pageId, designState))
    {
    }

    private static WizardViewModel DesignModel(WizardRequest request, string pageId, string? designState)
    {
        var preview = new WizardViewModel(request with { IsPreview = true }, (_, _, _) => throw new InvalidOperationException());
        if (preview.HasLayout)
        {
            preview.DesignPage(pageId, designState);
        }
        else
        {
            preview.SelectPage(pageId);
        }
        return preview;
    }

    internal WizardView(WizardViewModel model)
    {
        this.model = model;
        if (model.HasLayout)
        {
            NameScope.SetNameScope(this, new NameScope());
            Background = model.Background;
            Foreground = model.Foreground;
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        }
        else
        {
            AvaloniaXamlLoader.Load(this);
            extension = this.FindControl<ContentControl>("Extension")!;
        }
        DataContext = model;
        model.PageChanged += RefreshControls;
        RefreshControls();
    }

    private void RefreshControls()
    {
        if (updateControls is null || renderedPage != model.PageId || renderedLanguage != model.Language)
        {
            renderedPage = model.PageId;
            renderedLanguage = model.Language;
            if (extension is not null)
            {
                var renderer = new ControlRenderer(model);
                updateControls = renderer.Update;
                extension.Content = renderer.Build();
            }
            else
            {
                var renderer = new LayoutRenderer(model);
                updateControls = renderer.Update;
                Content = renderer.Build();
            }
        }
        updateControls();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        model.PageChanged -= RefreshControls;
        model.Dispose();
    }
}
