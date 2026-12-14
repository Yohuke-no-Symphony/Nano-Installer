using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using NanoInstaller.Compiler;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio.Tests;

/// <summary>Verifies expression and uninstall editing across the inspector, outline and layout library.</summary>
public sealed class ExpressionEditingTests
{
    /// <summary>Removing a custom property is explicit, so clearing an expression while typing preserves its key and comment.</summary>
    [AvaloniaTheory]
    [InlineData("Computed")]
    [InlineData("Variables")]
    public void InspectorCanManageCustomEntries(string group)
    {
        using var model = new StudioViewModel();
        model.Source = $"[{group}]\nValue=Directory ; keep";
        model.Select(group);
        var editor = new FieldEditor { DataContext = model };
        var window = new Window { Content = editor, Width = 480, Height = 450 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var input = editor.GetVisualDescendants().OfType<TextBox>()
                .Single(box => box.DataContext is StudioField && box.IsEffectivelyVisible);
            input.Text = "";
            Assert.NotNull(model.Script!.Find(group, "Value"));
            input.Text = "Scope";
            Assert.Contains("Value=Scope ; keep", model.Source);
            Assert.Contains(editor.GetVisualDescendants().OfType<Button>(), button =>
                button.IsEffectivelyVisible && button.Command == model.AddCommand);
            var field = Assert.Single(model.Fields);
            var remove = editor.GetVisualDescendants().OfType<Button>().Single(button =>
                button.IsEffectivelyVisible && button.Command == field.Remove);
            remove.Command!.Execute(null);
            Assert.Empty(model.Fields);
            Assert.Null(model.Script.Find(group, "Value"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>User-defined keys stay editable even when a name resembles a translated property.</summary>
    [Fact]
    public void ComputedValuesAreEditableAndReadOnlyToInputControls()
    {
        using var model = new StudioViewModel();
        model.Language = "zh-CN";
        model.Source = "[Layout]\nVersion=2\n[Controls.Label]\nType=Text\n[Controls.Input]\nType=TextBox";
        model.Select("Computed");
        Assert.True(model.CanAdd);
        Assert.Equal("计算值", model.SectionTitle);
        model.NewId = "Checked";
        model.AddCommand.Execute(null);
        var field = Assert.Single(model.Fields);
        Assert.Equal("Checked", field.DisplayName);
        Assert.False(field.HasChoices);
        field.Value = "if(Task.DesktopShortcut, 'Yes', 'No')";
        Assert.Equal(field.Value, model.Script!.Get("Computed", "Checked"));
        Assert.True(field.CanRemove);
        field.Remove!.Execute(null);
        Assert.Empty(model.Fields);
        model.UndoCommand.Execute(null);
        Assert.Equal(field.Value, Assert.Single(model.Fields).Value);
        model.Select("Controls.Label");
        Assert.Contains("Computed.Checked", model.Fields.Single(item => item.Key == "Binding").Choices);
        model.Select("Controls.Input");
        Assert.DoesNotContain("Computed.Checked", model.Fields.Single(item => item.Key == "Binding").Choices);
    }

    /// <summary>Every text binding offered by the inspector is accepted by the layout compiler.</summary>
    [Fact]
    public void ReadOnlyChoicesMatchTheCompiler()
    {
        var script = ScriptDocument.Parse(File.ReadAllText(ProjectTemplates.Resolve("Modern")));
        script.Set("Variables", "Region", "runtime:string:Default");
        script.Set("Computed", "Caption", "Region");
        script.Set("Tasks.Extra", "Name", "Extra");
        script.Set("Components.Tools", "Name", "Tools");
        var choices = ProjectOutline.EditorChoices(script, "Controls.ProductName", "Binding");
        Assert.Contains("Task.Extra", choices);
        Assert.Contains("Component.Tools", choices);
        Assert.Contains("Region", choices);
        Assert.Contains("Computed.Caption", choices);
        Assert.DoesNotContain("Uninstall.Cleanup", choices);
        Assert.DoesNotContain("Payload", choices);
        var controls = string.Concat(choices.Skip(1).Select((choice, index) =>
            $"\n[Controls.Bound{index}]\nPage=Welcome\nType=Text\nBinding={choice}\n"));
        ProjectCompiler.CompileDesign(script + controls, AppContext.BaseDirectory);
    }

    /// <summary>Uninstall actions are created as one undoable edit with an explicit opt-in condition.</summary>
    [Fact]
    public async Task UninstallActionsAreScopedAndLocalized()
    {
        using var model = new StudioViewModel();
        model.Language = "zh-CN";
        model.Select("Uninstall");
        var text = model.Fields.Single(field => field.Key == "CleanupText.zh-CN");
        text.Value = "同时清除配置";
        model.Select("UninstallActions");
        Assert.True(model.IsCollection);
        var source = model.Source;
        model.NewId = "Data";
        model.AddCommand.Execute(null);
        Assert.Equal("UninstallActions.Data", model.Section);
        Assert.Equal("RemoveDirectory", model.Script!.Get(model.Section, "Type"));
        Assert.Equal("ProductAppData", model.Script.Get(model.Section, "Root"));
        Assert.Equal(".", model.Script.Get(model.Section, "Target"));
        Assert.Equal("Uninstall.Cleanup", model.Script.Get(model.Section, "Condition"));
        var root = model.Fields.Single(field => field.Key == "Root");
        Assert.NotEqual(root.Value, root.SelectedChoice!.Label);
        var target = model.Fields.Single(field => field.Key == "Target");
        Assert.False(target.HasChoices);
        target.Value = "cache";
        Assert.Equal("cache", model.Script.Get(model.Section, "Target"));
        model.UndoCommand.Execute(null);
        model.UndoCommand.Execute(null);
        Assert.Equal(source, model.Source);
        model.RedoCommand.Execute(null);
        model.Select("UninstallActions.Data");
        await model.RemoveCommand.ExecuteAsync(null);
        Assert.Null(model.Script.Find("UninstallActions.Data"));
        Assert.Equal("同时清除配置", model.Script.Get("Uninstall", "CleanupText.zh-CN"));
    }

    /// <summary>Layout export keeps transitive expression dependencies without copying product cleanup policies.</summary>
    [Fact]
    public void LayoutExportIncludesOnlyReferencedComputedValues()
    {
        var script = ScriptDocument.Parse(File.ReadAllText(ProjectTemplates.Resolve("Modern")));
        script.Set("Variables", "CustomLabel", "runtime:string:Default");
        script.Set("Computed", "DisplayLabel", "CustomLabel");
        script.Set("Computed", "HeaderLabel", "Computed.DisplayLabel");
        script.Set("Computed", "InternalValue", "'private'");
        script.Set("Controls.ProductName", "Text.ja-JP", "{{Computed.HeaderLabel}}");
        script.Remove("Controls.ProductName", "Binding");
        script.Set("Uninstall", "CleanupText", "Remove user data");
        script.Set("UninstallActions.MyData", "Type", "RemoveDirectory");
        script.Set("UninstallActions.MyData", "Root", "ProductAppData");
        script.Set("UninstallActions.MyData", "Target", ".");
        script.Set("UninstallActions.MyData", "Condition", "Uninstall.Cleanup");
        var layout = ProjectTemplates.ReadLayout(script.ToString(), AppContext.BaseDirectory);
        var copy = LayoutTemplateStore.MakeProject(layout.Plan, "assets");
        Assert.Equal("runtime:string:Default", copy.Get("Variables", "CustomLabel"));
        Assert.Equal("CustomLabel", copy.Get("Computed", "DisplayLabel"));
        Assert.Equal("Computed.DisplayLabel", copy.Get("Computed", "HeaderLabel"));
        Assert.Null(copy.Find("Computed", "InternalValue"));
        Assert.Null(copy.Find("UninstallActions.MyData"));
        Assert.Null(copy.Find("Uninstall", "CleanupText"));
    }
}
