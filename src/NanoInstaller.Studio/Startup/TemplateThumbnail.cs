using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using NanoInstaller.Compiler;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

internal sealed class TemplateThumbnail : UserControl
{
    private WizardView? preview;
    private bool attached;
    private int revision;

    public TemplateThumbnail()
    {
        DataContextChanged += (_, _) => RenderAsync();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        attached = true;
        RenderAsync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        attached = false;
        Clear();
        base.OnDetachedFromVisualTree(e);
    }

    private void Clear()
    {
        revision++;
        Content = null;
        preview?.Dispose();
        preview = null;
    }

    private async void RenderAsync()
    {
        Clear();
        if (!attached || DataContext is not StudioTemplate item)
        {
            return;
        }
        var generation = revision;
        try
        {
            var directory = Path.GetDirectoryName(item.Path)!;
            var input = await Task.Run(() => ProjectTemplates.ReadLayout(File.ReadAllText(item.Path), directory));
            if (generation != revision)
            {
                return;
            }
            var plan = input.Plan;
            var options = new WizardOptions(@"C:\Programs\My App", false, false, true, Language: item.Language);
            var request = new WizardRequest(plan, options, IsPreview: true,
                Resources: input.Resources.ToDictionary(file => file.TargetPath, file => file.SourcePath),
                BaseDirectory: directory, OpenDefaultLogo: () => AssetLoader.Open(new("avares://NanoInstaller.Studio/Assets/NanoInstaller.png")));
            preview = new WizardView(request, plan.Layout["StartPage"])
            {
                Width = int.TryParse(plan.Window.GetValueOrDefault("Width"), out var width) ? width : 848,
                Height = int.TryParse(plan.Window.GetValueOrDefault("Height"), out var height) ? height : 568
            };
            Content = new Viewbox { Child = preview, Stretch = Stretch.Uniform };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (generation == revision)
            {
                Clear();
                Content = new TextBlock { Text = new StudioLabels(item.Language).Describe(error), TextWrapping = TextWrapping.Wrap, MaxLines = 4 };
            }
        }
    }
}
