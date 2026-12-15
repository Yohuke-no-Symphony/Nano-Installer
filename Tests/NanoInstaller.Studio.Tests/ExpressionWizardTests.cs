using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks the product's actual review layout and its live expression bindings.</summary>
public sealed class ExpressionWizardTests
{
    /// <summary>Editing a prior page never leaves stale values on the review page.</summary>
    [AvaloniaTheory]
    [InlineData(true, true, "桌面 · 开始菜单")]
    [InlineData(false, true, "仅开始菜单")]
    [InlineData(true, false, "仅桌面")]
    [InlineData(false, false, "不创建")]
    public async Task ReviewsEffectiveChoices(bool desktop, bool menu, string shortcuts)
    {
        var path = Path.GetFullPath("../../../../../examples/AegiNext.nsiw", AppContext.BaseDirectory);
        using var license = new LicenseFixture();
        var plan = ProjectCompiler.Compile(path, license.Defines, scanFiles: false).Plan;
        var request = new WizardRequest(plan, new(@"C:\Apps\Example", false, desktop, true, menu, Language: "zh-CN"),
            IsPreview: true, BaseDirectory: Path.GetDirectoryName(path));
        var window = new WizardWindow(request, (_, _, _) => throw new InvalidOperationException());
        try
        {
            window.Show();
            var model = Assert.IsType<WizardViewModel>(Assert.IsType<WizardView>(window.Content).DataContext);
            TextBlock Label(string id)
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                return window.GetVisualDescendants().OfType<TextBlock>().Single(x => Equals(x.Tag, id));
            }
            await model.ActAsync("Next");
            Assert.True(model.License);
            Assert.Equal(LicenseFixture.TEXT, model.Body);
            Assert.False(model.CanAdvance);
            model.Accepted = true;
            await model.ActAsync("Next");
            await model.ActAsync("Next");
            Assert.Equal("AegiNext 1.0.0", Label("SummaryProduct").Text);
            Assert.Equal("仅当前用户", Label("SummaryScope").Text);
            Assert.Equal(shortcuts, Label("SummaryShortcuts").Text);
            Assert.Equal("326 MiB", Label("SummaryRequiredSpace").Text);
            Assert.Equal(@"C:\Users\User\AppData\Local\Programs\AegiNext", model.State.Get("Install.DefaultDirectory"));
            await model.ActAsync("Back");
            model.AllUsers = true;
            Assert.Equal(@"C:\Program Files\AegiNext", model.State.Get("Install.DefaultDirectory"));
            Assert.Equal(model.Directory, model.State.Get("Install.DefaultDirectory"));
            model.DesktopShortcut = false;
            model.StartMenuShortcut = false;
            Assert.All(model.Tasks, task => Assert.False(task.Selected));
            foreach (var task in model.Tasks)
            {
                task.Selected = true;
            }
            model.Directory = @"D:\AegiNext\" + new string('字', 120);
            await model.ActAsync("Next");
            Assert.Equal("所有用户", Label("SummaryScope").Text);
            Assert.Contains("PATH", Label("SummaryTasks").Text);
            Assert.Contains(".aeginext", Label("SummaryTasks").Text);
            Assert.Equal("不创建", Label("SummaryShortcuts").Text);
            var label = Label("SummaryDirectory");
            Assert.Equal(model.Directory, label.Text);
            Assert.IsType<StackPanel>(label.Parent);
            Assert.True(label.Bounds.Width > Label("SummaryScope").Bounds.Width);
            Assert.True(label.Bounds.Height > Label("SummaryScope").Bounds.Height);
            model.Directory = @"C:\Next";
            Assert.Same(label, Label("SummaryDirectory"));
            Assert.Equal(model.Directory, label.Text);
            model.Language = "en-US";
            Assert.Equal("None", Label("SummaryShortcuts").Text);
            model.Language = "ja-JP";
            Assert.Equal("作成しない", Label("SummaryShortcuts").Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Drive changes hide and restore the whole row without hiding the package size.</summary>
    [AvaloniaFact]
    public async Task AvailableSpaceTracksTheTargetDrive()
    {
        var path = Path.GetFullPath("../../../../../examples/AegiNext.nsiw", AppContext.BaseDirectory);
        using var license = new LicenseFixture();
        var plan = ProjectCompiler.Compile(path, license.Defines, scanFiles: false).Plan;
        var environment = new WizardEnvironment("roaming", "local", "programs", drive => drive == @"D:\" ? 1024 : null);
        var request = new WizardRequest(plan, new(@"C:\App", false, false, false), IsPreview: true,
            BaseDirectory: Path.GetDirectoryName(path), RequiredBytes: 512, Environment: environment);
        var window = new WizardWindow(request, (_, _, _) => throw new InvalidOperationException());
        try
        {
            window.Show();
            var model = Assert.IsType<WizardViewModel>(Assert.IsType<WizardView>(window.Content).DataContext);
            await model.ActAsync("Next");
            Assert.True(model.License);
            Assert.Equal(LicenseFixture.TEXT, model.Body);
            Assert.False(model.CanAdvance);
            model.Accepted = true;
            await model.ActAsync("Next");
            await model.ActAsync("Next");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var controls = window.GetVisualDescendants().OfType<Control>().Where(control => control.Tag is string)
                .ToDictionary(control => (string)control.Tag!);
            var row = controls["SummaryAvailableSpaceRow"];
            Assert.False(row.IsVisible);
            Assert.Equal("512 B", Assert.IsType<TextBlock>(controls["SummaryRequiredSpace"]).Text);
            model.Directory = @"D:\App";
            Assert.True(row.IsVisible);
            Assert.Equal("1 KiB", Assert.IsType<TextBlock>(controls["SummaryAvailableSpace"]).Text);
            model.Directory = @"C:\App";
            Assert.False(row.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Runtime strings are not parsed a second time when used as a fallback title.</summary>
    [AvaloniaFact]
    public void CustomStepTitlePreservesLiteralInput()
    {
        var plan = new InstallPlan
        {
            SchemaVersion = 2,
            Layout = new() { ["StartPage"] = "Example" },
            Pages = [new("Example", new() { ["Type"] = "Custom", ["Title"] = "{{Directory}}" })]
        };
        var environment = new WizardEnvironment("roaming", "local", "programs", _ => null);
        using var model = new WizardViewModel(new(plan, new(@"D:\{{x}}", false, false, false), IsPreview: true,
            Environment: environment), (_, _, _) => throw new InvalidOperationException());
        Assert.Equal(@"D:\{{x}}", Assert.Single(model.Steps).Title);
        Assert.False(model.State.Matches("Disk.HasAvailable"));
        Assert.Equal("D:\\", model.State.Get("Install.Drive"));
        Assert.Empty(model.Space);
    }

    /// <summary>Computations, choice filters and Windows paths refresh from the same state.</summary>
    [AvaloniaFact]
    public void RendersPathsAndHiddenSelections()
    {
        var plan = new InstallPlan
        {
            Setup = new() { ["Id"] = "Example" },
            Computed = new() { ["Data"] = "path(System.AppData, Product.Id, 'bin/tool.exe')" },
            Tasks = [new("Tools", new() { ["Selected"] = "true", ["Name"] = "Tools",
                ["Name.ja-JP"] = "ツール", ["Condition"] = "Task.DesktopShortcut" })],
            Pages = [new("A", new() { ["Type"] = "Options", ["Title"] = "{{Computed.Data}}",
                ["Text"] = "{{join(' / ', Selection.Tasks, if(Task.Tools, 'enabled', 'disabled'))}}",
                ["Description"] = "{{{{Directory}}}} {{Directory}}" })]
        };
        using var model = new WizardViewModel(new(plan, new(@"C:\{{x}}", false, false, false, Language: "en-US"), IsPreview: true),
            (_, _, _) => throw new InvalidOperationException());
        model.SelectPage("A");
        Assert.Equal(@"C:\Users\User\AppData\Roaming\Example\bin\tool.exe", model.Title);
        Assert.Equal(@"{{Directory}} C:\{{x}}", model.Description);
        Assert.Equal("disabled", model.Body);
        Assert.Empty(model.Options.Tasks!);
        model.DesktopShortcut = true;
        Assert.Equal("Tools / enabled", model.Body);
        Assert.Equal("Tools", Assert.Single(model.Options.Tasks!));
        model.Language = "ja-JP";
        Assert.Equal("ツール / enabled", model.Body);
    }
}
