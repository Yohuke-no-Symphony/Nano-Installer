using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Threading;
using NanoInstaller.Core;
using NanoInstaller.Wizard;
using Xunit;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the actual wizard surface and the host handoff.</summary>
public sealed class WizardTests
{
    /// <summary>The installer receives options only after confirmation and launches on an explicit finish.</summary>
    [AvaloniaFact]
    public async Task InstallRequiresConfirmationAndFinishingControlsLaunch()
    {
        var request = Request();
        WizardOptions? submitted = null;
        var window = new WizardWindow(request, (options, progress, _) =>
        {
            submitted = options;
            progress.Report(new(.5, "Copying"));
            return Task.FromResult(new WizardResult(true));
        });
        try
        {
            window.Show();
            var view = Assert.IsType<WizardView>(window.Content);
            var next = view.FindControl<Button>("Primary")!;
            Click(next);
            var desktop = view.FindControl<CheckBox>("DesktopShortcut")!;
            desktop.IsChecked = true;
            Click(next);
            Assert.Null(submitted);
            Click(next);
            await Task.Yield();
            Assert.True(submitted?.DesktopShortcut);
            Assert.True(window.Success);
            view.FindControl<CheckBox>("Launch")!.IsChecked = true;
            Click(next);
            Assert.True(window.LaunchApplicationOnClose);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An upgrade preserves its original scope and installation directory.</summary>
    [AvaloniaFact]
    public void UpgradeCannotChangeScopeOrDirectory()
    {
        var window = new WizardWindow(Request() with { IsUpgrade = true }, (_, _, _) => throw new InvalidOperationException());
        try
        {
            window.Show();
            var view = Assert.IsType<WizardView>(window.Content);
            Click(view.FindControl<Button>("Primary")!);
            Assert.False(view.FindControl<TextBox>("Destination")!.IsEffectivelyEnabled);
            Assert.False(view.FindControl<RadioButton>("AllUsers")!.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A preview cannot invoke the installation callback or launch a product.</summary>
    [AvaloniaFact]
    public async Task PreviewCannotCallRealInstaller()
    {
        var calls = 0;
        var window = new WizardWindow(Request() with { IsPreview = true }, (_, _, _) =>
        {
            calls++;
            return Task.FromResult(new WizardResult(false));
        });
        try
        {
            window.Show();
            var next = ((WizardView)window.Content!).FindControl<Button>("Primary")!;
            Click(next);
            Click(next);
            Click(next);
            for (var index = 0; index < 100 && !window.Success; index++)
            {
                await Task.Delay(30);
            }
            Assert.True(window.Success);
            Assert.Equal(0, calls);
            Assert.False(window.LaunchApplicationOnClose);
        }
        finally
        {
            window.Close();
        }
    }

    private static WizardRequest Request()
    {
        var plan = new InstallPlan();
        plan.Setup["Name"] = "Example";
        plan.Setup["Version"] = "1.2.3";
        plan.Setup["DirectoryName"] = "Example";
        return new(plan, new(Path.Combine(Path.GetTempPath(), "Example"), false, false, false));
    }

    private static void Click(Button button)
    {
        Dispatcher.UIThread.RunJobs();
        var top = TopLevel.GetTopLevel(button)!;
        top.UpdateLayout();
        Assert.True(button.IsEffectivelyEnabled);
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), top)!.Value;
        top.MouseDown(point, MouseButton.Left);
        top.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
