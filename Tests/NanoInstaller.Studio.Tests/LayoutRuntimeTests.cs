using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the shared whole-window rendering path and installation guards.</summary>
public sealed class LayoutRuntimeTests
{
    /// <summary>A single page requires an explicit install, supports retry and cannot start twice.</summary>
    [AvaloniaFact]
    public async Task SinglePageFailureRetryAndFinish()
    {
        var request = Request();
        var calls = 0;
        var finished = false;
        using var model = new WizardViewModel(request, async (_, _, token) =>
        {
            if (++calls == 1)
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            return new(calls == 3, "bad archive");
        });
        model.CloseRequested += success => finished = success;
        await model.NextAsync();
        await model.ActAsync("Finish");
        await model.ActAsync("Retry");
        Assert.Equal(0, calls);
        Assert.False(finished);
        var attempt = model.ActAsync("Install");
        Assert.True(model.Busy);
        Assert.Equal("Installing", model.LayoutState);
        Assert.Equal("Main", model.PageId);
        await model.ActAsync("Install");
        await model.ActAsync("Finish");
        Assert.Equal(1, calls);
        Assert.False(finished);
        model.Cancel();
        await attempt;
        Assert.Equal("Failed", model.LayoutState);
        Assert.Equal(model.Labels.Cancelled, model.Error);
        await model.ActAsync("Retry");
        Assert.Equal("bad archive", model.Error);
        await model.ActAsync("Retry");
        Assert.True(model.Success);
        Assert.Equal("Finished", model.LayoutState);
        await model.ActAsync("Install");
        Assert.Equal(3, calls);
        await model.ActAsync("Finish");
        Assert.True(finished);
    }

    /// <summary>Conditional pages, navigation history and all active licenses constrain installation.</summary>
    [AvaloniaFact]
    public async Task NavigationCannotBypassLicensesOrProgress()
    {
        var request = Request();
        var plan = request.Plan;
        plan.Pages[0].Values["Next"] = "Skipped";
        plan.Pages.Add(Item("Skipped", "Custom", ("Condition", "Extra")));
        plan.Pages.Add(Item("Terms", "License"));
        plan.Pages.Add(Item("Review", "Summary"));
        plan.Pages.Add(Item("Copy", "Progress"));
        plan.Pages.Add(Item("Done", "Finish"));
        plan.Controls.Add(Item("Legal", "LicenseViewer", ("Page", "Terms")));
        var calls = 0;
        using var model = new WizardViewModel(request, (_, _, _) => Task.FromResult(new WizardResult(++calls == 1)));
        await model.ActAsync("GoTo", "Review");
        await model.ActAsync("GoTo", "Done");
        await model.ActAsync("Install");
        Assert.Equal("Main", model.PageId);
        Assert.Equal(0, calls);
        await model.NextAsync();
        Assert.Equal("Terms", model.PageId);
        await model.NextAsync();
        Assert.Equal("Terms", model.PageId);
        model.Accepted = true;
        await model.NextAsync();
        Assert.Equal("Review", model.PageId);
        model.Back();
        Assert.Equal("Terms", model.PageId);
        model.Back();
        Assert.Equal("Main", model.PageId);
        model.SetValue("Extra", "true");
        await model.NextAsync();
        Assert.Equal("Skipped", model.PageId);
        await model.NextAsync();
        model.Accepted = true;
        await model.NextAsync();
        await model.NextAsync();
        Assert.Equal(0, calls);
        await model.ActAsync("Install");
        Assert.Equal("Done", model.PageId);
        Assert.Equal(1, calls);
    }

    /// <summary>A change in the agreement invalidates consent and returns the wizard to the page for review.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConsentFollowsDisplayedAgreement(bool external)
    {
        using var license = new LicenseFixture();
        var request = Request() with { IsPreview = true };
        var plan = request.Plan;
        var page = Item("Terms", "License");
        var viewer = Item("Agreement", "LicenseViewer", ("Page", "Terms"));
        plan.Pages.Add(page);
        plan.Pages.Add(Item("Review", "Summary"));
        plan.Controls.Add(viewer);
        if (external)
        {
            page.Values["LicenseFile"] = license.Defines["License"];
            page.Values["LicenseFile.ja-JP"] = Path.Combine(Path.GetDirectoryName(page.Get("LicenseFile"))!, "missing.txt");
        }
        else
        {
            viewer.Values["Text"] = "English";
            viewer.Values["Text.ja-JP"] = "日本語";
        }
        using var model = new WizardViewModel(request, (_, _, _) => throw new InvalidOperationException());
        model.Language = "en-US";
        await model.ActAsync("Next");
        Assert.True(model.CanAccept);
        model.Accepted = true;
        await model.ActAsync("Next");
        Assert.Equal("Review", model.PageId);
        model.Language = "zh-CN";
        Assert.Equal("Review", model.PageId);
        model.Language = "ja-JP";
        Assert.True(model.License);
        Assert.False(model.Accepted);
        Assert.False(model.CanAdvance);
        Assert.Equal(!external, model.CanAccept);
        model.Accepted = true;
        await model.ActAsync("Next");
        Assert.Equal(external ? "Terms" : "Review", model.PageId);
    }

    /// <summary>Preview uses the actual actions, dimensions and style resolution but never installs or launches.</summary>
    [AvaloniaFact]
    public async Task InteractivePreviewAndWindowProperties()
    {
        var request = Request() with { IsPreview = true };
        var plan = request.Plan;
        plan.Styles.Add(new("Primary", new() { ["Background"] = "#202040", ["FontSize"] = "15" }));
        plan.Controls.Add(Item("Toggle", "Button", ("Page", "Main"), ("Binding", "Extra"), ("Action", "Toggle")));
        plan.Controls.Add(Item("Conditional", "Text", ("Page", "Main"), ("Condition", "Extra"), ("Binding", "ProductName")));
        plan.Controls.Add(Item("Run", "Button", ("Page", "Main"), ("Action", "Install"), ("Style", "Primary"),
            ("FontSize", "18"), ("State", "Ready")));
        plan.Controls.Add(Item("Installing", "ProgressBar", ("Page", "Main"), ("State", "Installing")));
        plan.Controls.Add(Item("Finish", "Button", ("Page", "Main"), ("Action", "Finish"), ("State", "Finished")));
        var installed = false;
        var simulated = false;
        var window = new WizardWindow(request with
        {
            Simulate = (options, _) =>
            {
                simulated = options.Variables!["Extra"].Equals("true", StringComparison.OrdinalIgnoreCase);
                return Task.CompletedTask;
            }
        }, (_, _, _) =>
        {
            installed = true;
            return Task.FromResult(new WizardResult(true));
        });
        try
        {
            window.Show();
            Flush(window);
            Assert.Equal(960, window.Width);
            Assert.Equal(650, window.Height);
            Assert.False(window.CanResize);
            Assert.Equal("Custom setup", window.Title);
            Assert.Single(window.GetVisualDescendants().OfType<WizardView>());
            Assert.Equal(1, window.GetVisualDescendants().OfType<Control>().Count(control => control.Tag as string == "Host"));
            var button = Find<Button>(window, "Run");
            Assert.Equal(18, button.FontSize);
            Assert.Equal(Color.Parse("#202040"), Assert.IsAssignableFrom<ISolidColorBrush>(button.Background).Color);
            Assert.False(Find<TextBlock>(window, "Conditional").IsEffectivelyVisible);
            Click(window, "Toggle");
            Assert.True(Find<TextBlock>(window, "Conditional").IsEffectivelyVisible);
            Assert.Equal("Product", Find<TextBlock>(window, "Conditional").Text);
            Click(window, "Run");
            Assert.True(Find<ProgressBar>(window, "Installing").IsEffectivelyVisible);
            Assert.False(Find<Button>(window, "Run").IsEffectivelyVisible);
            for (var i = 0; i < 80 && !window.Success; i++)
            {
                await Task.Delay(30);
            }
            Assert.True(window.Success);
            Assert.True(simulated);
            Assert.False(installed);
            Click(window, "Finish");
            Assert.False(window.IsVisible);
            Assert.False(window.LaunchApplicationOnClose);
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }
        }
    }

    /// <summary>Design state can expose failed and finished controls without running an installation.</summary>
    [AvaloniaFact]
    public void DesignStateDoesNotCreateLegacyPages()
    {
        var request = Request();
        request.Plan.Controls.Add(Item("Retry", "Button", ("Page", "Main"), ("Action", "Retry"), ("State", "Failed")));
        request.Plan.Controls.Add(Item("Error", "ErrorText", ("Page", "Main"), ("State", "Failed")));
        using var view = new WizardView(request, "Main", "Failed");
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Flush(window);
            Assert.True(Find<Button>(window, "Retry").IsEffectivelyVisible);
            Assert.NotEmpty(Find<TextBlock>(window, "Error").Text!);
            Assert.Null(view.FindControl<Button>("Primary"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Compiled templates support real pointer navigation and a complete simulated installation.</summary>
    [AvaloniaTheory]
    [InlineData("templates/Default.nsiw", "zh-CN")]
    [InlineData("templates/layouts/Quick.nsiw", "en-US")]
    [InlineData("examples/AegiNext.nsiw", "ja-JP")]
    public async Task CompiledTemplatesRunWithoutInstallation(string file, string language)
    {
        var path = Path.GetFullPath(file, Path.GetFullPath("../../../../../", AppContext.BaseDirectory));
        using var license = new LicenseFixture();
        var input = ProjectCompiler.Compile(path, license.Defines, scanFiles: false);
        var plan = input.Plan;
        var quick = file.EndsWith("Quick.nsiw", StringComparison.Ordinal);
        var options = new WizardOptions(@"C:\Apps\Example", false, false, true, Language: language);
        var previewed = false;
        var installed = false;
        var request = new WizardRequest(plan, options, IsPreview: true, BaseDirectory: Path.GetDirectoryName(path),
            Simulate: (selected, _) =>
            {
                previewed = selected.Language == language && selected.DesktopShortcut;
                return Task.CompletedTask;
            });
        var window = new WizardWindow(request, (_, _, _) =>
        {
            installed = true;
            return Task.FromResult(new WizardResult(true));
        });
        try
        {
            window.Show();
            Flush(window);
            var view = Assert.IsType<WizardView>(window.Content);
            var model = Assert.IsType<WizardViewModel>(view.DataContext);
            Assert.Equal(language, model.Language);
            Assert.NotNull(Find<Image>(window, "ProductIcon").Source);
            if (plan.Get("Id") == "AegiNext")
            {
                var content = Find<StackPanel>(window, "WelcomeArea");
                Assert.Equal(["ProductIcon", "Introduction"], content.Children.Select(child => child.Tag));
                Assert.Equal(TextAlignment.Center, Find<TextBlock>(window, "Introduction").TextAlignment);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(),
                    text => text.IsEffectivelyVisible && text.Text?.Contains(plan.Get("Version"), StringComparison.Ordinal) == true);
                var next = Find<Button>(window, "WelcomeProceed");
                var cancel = Find<Button>(window, "Cancel");
                Assert.InRange(Math.Abs(next.TranslatePoint(default, window)!.Value.Y -
                    cancel.TranslatePoint(default, window)!.Value.Y), 0, 1);
            }
            if (quick)
            {
                Assert.False(Find<Grid>(window, "ChooseDirectoryPicker").IsEffectivelyVisible);
                Click(window, "Advanced");
                Assert.True(Find<Grid>(window, "ChooseDirectoryPicker").IsEffectivelyVisible);
                Click(window, "Advanced");
                Assert.False(Find<Grid>(window, "ChooseDirectoryPicker").IsEffectivelyVisible);
                Click(window, "Advanced");
            }
            else
            {
                Assert.False(Find<Button>(window, "Back").IsEffectivelyEnabled);
                Assert.Equal(model.Labels.Next, Find<Button>(window, "WelcomeProceed").Content);
                Click(window, "WelcomeProceed");
                if (plan.Get("Id") == "AegiNext")
                {
                    Assert.True(model.License);
                    Assert.False(Find<Button>(window, "LicenseProceed").IsEffectivelyEnabled);
                    var accept = Find<Grid>(window, "Agreement").Children.OfType<CheckBox>().Single();
                    accept.IsChecked = true;
                    Flush(window);
                    Click(window, "LicenseProceed");
                }
                Assert.Equal("Options", model.PageId);
                Click(window, "Back");
                if (plan.Get("Id") == "AegiNext")
                {
                    Assert.True(model.Accepted);
                    Click(window, "LicenseProceed");
                }
                else
                {
                    Assert.Equal("Welcome", model.PageId);
                    Click(window, "WelcomeProceed");
                }
            }
            var choice = Find<WrapPanel>(window, "ChooseShortcutOptions").Children.OfType<CheckBox>().First();
            choice.BringIntoView();
            Flush(window);
            var point = choice.TranslatePoint(new Point(12, choice.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Flush(window);
            Assert.True(model.DesktopShortcut);
            if (quick)
            {
                Click(window, "WelcomeProceed");
            }
            else
            {
                Click(window, "OptionsProceed");
                Assert.Equal("Summary", model.PageId);
                Assert.False(previewed);
                Click(window, "SummaryProceed");
            }
            Assert.Equal("Installing", model.LayoutState);
            Assert.True(Find<ProgressBar>(window, "Meter").IsEffectivelyVisible);
            for (var i = 0; i < 80 && !window.Success; i++)
            {
                await Task.Delay(30);
            }
            Assert.Equal("Finished", model.LayoutState);
            Assert.True(previewed);
            Assert.False(installed);
            Assert.True(Find<CheckBox>(window, "Launch").IsEffectivelyVisible);
            Click(window, "Done");
            Assert.False(window.IsVisible);
            Assert.False(window.LaunchApplicationOnClose);
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }
        }
    }

    /// <summary>Every public control is created by the static factory and tagged for the Studio selection layer.</summary>
    [AvaloniaFact]
    public void FullVocabularyRendersWithoutLegacyChrome()
    {
        var request = Request();
        var plan = request.Plan;
        plan.Controls.Add(Item("Form", "StackPanel", ("Page", "Main")));
        foreach (var type in LayoutVocabulary.Controls.Where(name => name != "PageHost"))
        {
            plan.Controls.Add(Item("Example" + type, type, ("Parent", "Form"), ("Page", "Main")));
        }
        plan.Controls.Add(Item("Row", "Text", ("Page", "Main"), ("Parent", "ExampleCanvas"), ("X", "5"), ("Y", "7")));
        plan.Controls.Add(Item("Brand", "Image", ("Page", "Main"), ("Parent", "Form"), ("Binding", "Logo")));
        plan.Controls.Add(Item("Columns", "Grid", ("Page", "Main"), ("Parent", "Form"), ("Columns", "Auto,*,42"), ("Rows", "Auto,2*")));
        plan.Controls.Add(Item("Caption", "Text", ("Page", "Main"), ("Parent", "Columns"), ("Column", "1"), ("ColumnSpan", "2"),
            ("FontWeight", "Bold"), ("FontFamily", "Arial"), ("Foreground", "#2211BB"), ("TextAlignment", "Center")));
        using var view = new WizardView(request, "Main");
        var window = new Window { Width = 900, Height = 680, Content = view };
        try
        {
            window.Show();
            Flush(window);
            var ids = view.GetVisualDescendants().OfType<Control>().Select(control => control.Tag).OfType<string>();
            Assert.Equal(plan.Controls.Select(item => item.Id).Order(), ids.Order());
            Assert.Equal(5, Canvas.GetLeft(Find<TextBlock>(window, "Row")));
            Assert.Equal(7, Canvas.GetTop(Find<TextBlock>(window, "Row")));
            Assert.Equal(3, Find<Grid>(window, "Columns").ColumnDefinitions.Count);
            var caption = Find<TextBlock>(window, "Caption");
            Assert.Equal(1, Grid.GetColumn(caption));
            Assert.Equal(2, Grid.GetColumnSpan(caption));
            Assert.Equal(FontWeight.Bold, caption.FontWeight);
            Assert.Equal(TextAlignment.Center, caption.TextAlignment);
            Assert.NotNull(Find<Image>(window, "Brand").Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Typing and changing language keep bindings live and never unlock upgrade options.</summary>
    [AvaloniaFact]
    public void LiveFieldsPreserveFocusGuardInvalidValuesAndLockUpgrades()
    {
        var request = Request() with { IsUpgrade = true };
        var plan = request.Plan;
        plan.Variables["Count"] = "1";
        plan.VariableTypes["Count"] = "int";
        plan.Window["Title.ja-JP"] = "Setup JP";
        plan.Controls.Add(Item("Input", "TextBox", ("Page", "Main"), ("Binding", "Count")));
        plan.Controls.Add(Item("Visible", "Text", ("Page", "Main"), ("Condition", "Count > 1"), ("Binding", "Count")));
        plan.Controls.Add(Item("Error", "ErrorText", ("Page", "Main")));
        plan.Controls.Add(Item("Location", "DirectoryPicker", ("Page", "Main")));
        plan.Controls.Add(Item("Scope", "ScopeSelector", ("Page", "Main")));
        plan.Controls.Add(Item("Language", "LanguageSelector", ("Page", "Main")));
        plan.Controls.Add(Item("Run", "Button", ("Page", "Main"), ("Action", "Install")));
        var window = new WizardWindow(request, (_, _, _) => throw new InvalidOperationException());
        try
        {
            window.Show();
            Flush(window);
            var input = Find<TextBox>(window, "Input");
            Assert.True(input.Focus());
            Assert.False(Find<TextBlock>(window, "Visible").IsVisible);
            input.Text = "not valid";
            Flush(window);
            Assert.False(Find<Button>(window, "Run").IsEnabled);
            Assert.NotEmpty(Find<TextBlock>(window, "Error").Text!);
            input.Text = "7";
            Flush(window);
            Assert.True(Find<Button>(window, "Run").IsEnabled);
            Assert.True(Find<TextBlock>(window, "Visible").IsVisible);
            Assert.Equal("7", Find<TextBlock>(window, "Visible").Text);
            Assert.Same(input, Find<TextBox>(window, "Input"));
            Assert.True(input.IsFocused);
            Assert.False(Find<Grid>(window, "Location").IsEnabled);
            Assert.False(Find<WrapPanel>(window, "Scope").IsEnabled);
            Find<ComboBox>(window, "Language").SelectedItem = "ja-JP";
            Flush(window);
            Assert.Equal("7", Find<TextBox>(window, "Input").Text);
            Assert.Equal("Setup JP", window.Title);
            Assert.Equal(new WizardLabels("ja-JP").Upgrade, Find<Button>(window, "Run").Content);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Shared page-scoped controls occupy the same footer slot and follow navigation in both directions.</summary>
    [AvaloniaFact]
    public void OnPageRestrictsSharedFooterButtonsAndContainers()
    {
        var request = Request();
        var plan = request.Plan;
        plan.Pages.Add(Item("Options", "Options"));
        plan.Controls.Add(Item("Advance", "Button", ("Scope", "Shared"), ("Parent", "Root"), ("Action", "Next"),
            ("OnPage", "main"), ("State", "Ready")));
        plan.Controls.Add(Item("Actions", "StackPanel", ("Scope", "Shared"), ("Parent", "Root"), ("OnPage", "OPTIONS")));
        plan.Controls.Add(Item("Return", "Button", ("Scope", "Shared"), ("Parent", "Actions"), ("Action", "Back")));
        var window = new WizardWindow(request, (_, _, _) => throw new InvalidOperationException());
        try
        {
            window.Show();
            Flush(window);
            Assert.True(Find<Button>(window, "Advance").IsEffectivelyVisible);
            Assert.False(Find<Button>(window, "Return").IsEffectivelyVisible);
            Click(window, "Advance");
            Assert.False(Find<Button>(window, "Advance").IsEffectivelyVisible);
            Assert.True(Find<Button>(window, "Return").IsEffectivelyVisible);
            Click(window, "Return");
            Assert.True(Find<Button>(window, "Advance").IsEffectivelyVisible);
            Assert.False(Find<Button>(window, "Return").IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    private static WizardRequest Request()
    {
        var plan = new InstallPlan { SchemaVersion = 2 };
        plan.Setup["Name"] = "Product";
        plan.Window["Width"] = "960";
        plan.Window["Height"] = "650";
        plan.Window["CanResize"] = "false";
        plan.Window["Title"] = "Custom setup";
        plan.Layout["Root"] = "Root";
        plan.Layout["StartPage"] = "Main";
        plan.Layout["Version"] = "2";
        plan.Variables["Extra"] = "false";
        plan.VariableTypes["Extra"] = "bool";
        plan.Pages.Add(Item("Main", "Custom"));
        plan.Controls.Add(Item("Root", "Grid", ("Scope", "Shared")));
        plan.Controls.Add(Item("Host", "PageHost", ("Scope", "Shared"), ("Parent", "Root")));
        return new(plan, new(Path.GetTempPath(), false, true, true));
    }

    private static PlanItem Item(string id, string type, params (string Key, string Value)[] values)
    {
        var item = new PlanItem(id, new(StringComparer.OrdinalIgnoreCase) { ["Type"] = type });
        foreach (var (key, value) in values)
        {
            item.Values[key] = value;
        }
        return item;
    }

    private static T Find<T>(Window window, string id) where T : Control
    {
        return window.GetVisualDescendants().OfType<T>().Single(control => control.Tag as string == id);
    }

    private static void Click(Window window, string id)
    {
        Flush(window);
        var button = Find<Button>(window, id);
        Assert.True(button.IsEffectivelyEnabled);
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Flush(window);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
