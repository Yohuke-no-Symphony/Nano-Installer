using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NanoInstaller.Core;
using NanoInstaller.Wizard;
using Xunit;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks state transitions, localization, custom controls and retry safety.</summary>
public sealed class WizardRuntimeTests
{
    /// <summary>A cancelled attempt is drained before returning to review or retrying.</summary>
    [AvaloniaFact]
    public async Task CancellationFailureAndRetryDoNotLaunchEarly()
    {
        var request = new WizardRequest(new(), new(Path.GetTempPath(), false, true, true));
        var calls = 0;
        using var model = new WizardViewModel(request, async (_, _, token) =>
        {
            if (++calls == 1)
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            return new(calls == 3, "Copy failed");
        });
        await model.NextAsync();
        await model.NextAsync();
        Assert.True(model.Summary);
        var attempt = model.NextAsync();
        Assert.True(model.Busy);
        Assert.False(model.CanBack);
        Assert.False(model.CanAdvance);
        model.Cancel();
        await attempt;
        Assert.False(model.Success);
        Assert.Equal(model.Labels.Cancelled, model.Error);
        model.Back();
        Assert.True(model.Summary);
        await model.NextAsync();
        Assert.Equal("Copy failed", model.Error);
        Assert.False(model.Success);
        await model.NextAsync();
        Assert.True(model.Success);
        Assert.True(model.Finished);
        Assert.Equal(3, calls);
    }

    /// <summary>Invalid runtime variables block progress and language changes reach setup.</summary>
    [AvaloniaFact]
    public async Task TypedVariablesAndLocalizedSelectionArePassedToInstaller()
    {
        var plan = new InstallPlan();
        plan.Setup["Name"] = "Workshop";
        plan.Components.Add(new("main", new() { ["Required"] = "true", ["Name.ja-JP"] = "本体" }));
        plan.Tasks.Add(new("extra", new() { ["Selected"] = "true", ["Condition"] = "Count > 1" }));
        plan.Variables["Count"] = "1";
        plan.VariableTypes["Count"] = "int";
        var request = new WizardRequest(plan, new(Path.GetTempPath(), false, false, false));
        WizardOptions? actual = null;
        using var model = new WizardViewModel(request, (options, _, _) =>
        {
            actual = options;
            return Task.FromResult(new WizardResult(true));
        });
        model.Language = "ja-JP";
        Assert.Equal("本体", Assert.Single(model.Components).Name);
        Assert.False(model.HasTasks);
        model.SetValue("Count", "not a number");
        Assert.False(model.CanAdvance);
        await model.NextAsync();
        Assert.True(model.Welcome);
        model.SetValue("Count", "3");
        Assert.True(model.CanAdvance);
        await model.NextAsync();
        Assert.True(model.HasTasks);
        await model.NextAsync();
        await model.NextAsync();
        Assert.NotNull(actual);
        Assert.Equal("ja-JP", actual.Language);
        Assert.Equal("3", actual.Variables!["Count"]);
        Assert.Equal("main", Assert.Single(actual.Components!));
        Assert.Equal("extra", Assert.Single(actual.Tasks!));
    }

    /// <summary>Every advertised control can render under a nested layout with compiled bindings.</summary>
    [AvaloniaFact]
    public void FullToolboxRendersInTheSharedSandboxedPreview()
    {
        using var studio = new StudioViewModel();
        studio.AddControlAt("StackPanel", 0, 0);
        foreach (var type in studio.Toolbox)
        {
            studio.AddControlAt(type, 0, 0, "StackPanel1");
        }
        var preview = studio.CreatePreview();
        Assert.NotNull(preview);
        using var view = new WizardView(preview, "Welcome");
        var window = new Window { Width = 848, Height = 568, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var items = view.GetVisualDescendants().OfType<Control>().Where(item => item.Tag is string).ToArray();
            Assert.Equal(studio.Toolbox.Length + 1, items.Length);
        }
        finally
        {
            window.Close();
        }
    }
    /// <summary>A license page added after the defaults is still visited before confirmation.</summary>
    [AvaloniaFact]
    public async Task RequiredLicenseCannotBeSkippedByNewPageOrder()
    {
        using var studio = new StudioViewModel();
        studio.Select("Pages");
        studio.NewId = "Agreement";
        studio.Add();
        var request = studio.CreatePreview();
        Assert.NotNull(request);
        using var model = new WizardViewModel(request, (_, _, _) => throw new InvalidOperationException());
        await model.NextAsync();
        await model.NextAsync();
        Assert.True(model.License);
        Assert.False(model.CanAdvance);
        await model.NextAsync();
        Assert.True(model.License);
        model.Accepted = true;
        await model.NextAsync();
        Assert.True(model.Summary);
    }
}
