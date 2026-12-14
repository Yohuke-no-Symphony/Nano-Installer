using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NanoInstaller.Core;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises live expressions on pages using the original wizard controls.</summary>
public sealed class LegacyExpressionTests
{
    /// <summary>Edits update conditional content without replacing the input or losing focus.</summary>
    [AvaloniaFact]
    public void EditsKeepTheExtensionAndRefreshItsConditionalChildren()
    {
        var plan = new InstallPlan
        {
            Pages = [new("Intro", new() { ["Type"] = "Welcome" })],
            Variables = new() { ["Count"] = "1" },
            VariableTypes = new() { ["Count"] = "int" },
            Computed = new() { ["Expanded"] = "Count > 1" },
            Components = [new("Tools", new() { ["Condition"] = "Computed.Expanded", ["Selected"] = "true" })],
            Controls =
            [
                new("Form", new() { ["Page"] = "Intro", ["Type"] = "Grid", ["Width"] = "360", ["Height"] = "180" }),
                new("Input", new() { ["Page"] = "Intro", ["Parent"] = "Form", ["Type"] = "TextBox", ["Binding"] = "Count" }),
                new("Suggestion", new() { ["Page"] = "Intro", ["Parent"] = "Form", ["Type"] = "TextBox",
                    ["Text"] = "{{Directory}}" }),
                new("Details", new() { ["Page"] = "Intro", ["Parent"] = "Form", ["Type"] = "Text",
                    ["Condition"] = "Computed.Expanded", ["Text"] = "{{Directory}} · {{Count}} · {{Selection.Components}}" }),
                new("Choices", new() { ["Page"] = "Intro", ["Parent"] = "Form", ["Type"] = "ComponentList" }),
                new("Continue", new() { ["Page"] = "Intro", ["Type"] = "Button", ["Text"] = "Continue {{Count}}",
                    ["Text.ja-JP"] = "次へ {{Count}}", ["Condition"] = "Computed.Expanded", ["Y"] = "190", ["Height"] = "40" })
            ]
        };
        var request = new WizardRequest(plan, new(@"C:\App", false, false, false, Language: "en-US"), IsPreview: true);
        var window = new WizardWindow(request, (_, _, _) => throw new InvalidOperationException());
        try
        {
            window.Show();
            var view = Assert.IsType<WizardView>(window.Content);
            var model = Assert.IsType<WizardViewModel>(view.DataContext);
            var extension = view.FindControl<ContentControl>("Extension")!;
            var canvas = Assert.IsType<Canvas>(extension.Content);
            model.Directory = @"D:\App";
            Assert.Same(canvas, extension.Content);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            T Find<T>(string id) where T : Control =>
                extension.GetVisualDescendants().OfType<T>().Single(control => Equals(control.Tag, id));

            var input = Find<TextBox>("Input");
            var suggestion = Find<TextBox>("Suggestion");
            Assert.Equal(@"D:\App", suggestion.Text);
            suggestion.Text = "custom";
            var details = Find<TextBlock>("Details");
            var tools = Assert.IsType<CheckBox>(Assert.Single(Find<StackPanel>("Choices").Children));
            var next = Find<Button>("Continue");
            Assert.True(input.Focus());
            Assert.False(details.IsVisible);
            Assert.False(tools.IsVisible);
            Assert.False(next.IsVisible);
            Assert.Equal(180, canvas.MinHeight);
            input.Text = "";
            Assert.False(model.CanAdvance);
            Assert.Empty(input.Text!);
            input.Text = "7";
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(model.CanAdvance);
            Assert.Same(input, Find<TextBox>("Input"));
            Assert.True(input.IsFocused);
            Assert.Equal("custom", suggestion.Text);
            Assert.True(details.IsVisible);
            Assert.True(tools.IsVisible);
            Assert.True(tools.IsChecked);
            Assert.True(next.IsVisible);
            Assert.Equal(230, canvas.MinHeight);
            Assert.Equal(@"D:\App · 7 · Tools", details.Text);
            Assert.Equal("Continue 7", next.Content);
            tools.IsChecked = false;
            Assert.Empty(model.Options.Components!);
            Assert.Equal(@"D:\App · 7 · ", details.Text);
            input.Text = "1";
            Assert.False(tools.IsVisible);
            Assert.False(details.IsVisible);
            Assert.Equal(180, canvas.MinHeight);
            input.Text = "3";
            model.Language = "ja-JP";
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal("3", Find<TextBox>("Input").Text);
            Assert.Equal("次へ 3", Find<Button>("Continue").Content);
        }
        finally
        {
            window.Close();
        }
    }
}
