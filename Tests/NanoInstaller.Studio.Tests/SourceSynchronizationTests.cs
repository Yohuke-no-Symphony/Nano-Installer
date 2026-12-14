namespace NanoInstaller.Studio.Tests;

/// <summary>Checks that source edits keep the outline and inspector synchronized without rebuilding stable controls.</summary>
public sealed class SourceSynchronizationTests
{
    /// <summary>A value edit updates existing bindings and preserves empty assignments and undo boundaries.</summary>
    [Fact]
    public void ValueEditsReuseTheOutlineAndInspectorWithoutWritingBack()
    {
        const string original = "[Setup]\nName=Demo\nScope=CurrentUser";
        const string changed = "[Setup]\nName= ; keep\nScope=AllUsers";
        using var model = new StudioViewModel { Mode = 2, Source = original };
        var nodes = model.Nodes;
        var selected = model.Selected;
        var fields = model.Fields;
        var groups = model.FieldGroups;
        var name = fields.Single(field => field.Key == "Name");
        Assert.PropertyChanged(name, nameof(StudioField.Value), () => model.Source = changed);
        Assert.Same(nodes, model.Nodes);
        Assert.Same(selected, model.Selected);
        Assert.Same(fields, model.Fields);
        Assert.Same(groups, model.FieldGroups);
        Assert.Empty(name.Value);
        Assert.Equal("AllUsers", fields.Single(field => field.Key == "Scope").Value);
        Assert.Equal(changed, model.Source);
        model.UndoCommand.Execute(null);
        Assert.Equal(original, model.Source);
        Assert.Equal("Demo", name.Value);
        name.Value = "Edited";
        Assert.Equal("Edited", model.Script!.Get("Setup", "Name"));
    }

    /// <summary>Structural changes replace stale choices, translated labels and type-specific properties.</summary>
    [Fact]
    public void RefreshesReferencesLabelsAndControlProperties()
    {
        const string source = "[Layout]\nVersion=2\n[Controls.Caption]\nType=Text";
        using var model = new StudioViewModel { Language = "en-US", Source = source };
        model.Select("Controls.Caption");
        var nodes = model.Nodes;
        var fields = model.Fields;
        model.Source += "\n[Variables]\nAlias=runtime:string:Demo";
        Assert.Same(nodes, model.Nodes);
        Assert.NotSame(fields, model.Fields);
        Assert.Contains("Alias", model.Fields.Single(field => field.Key == "Binding").Choices);
        model.Language = "zh-CN";
        Assert.Equal("基本设置", model.FieldGroups[0].Header);
        Assert.Equal("定位引用项", model.Fields.Single(field => field.Key == "Parent").ReferenceLabel);
        model.Source = source.Replace("Type=Text", "Type=Button");
        Assert.Equal("Button", model.Selected!.ControlType);
        Assert.Contains(model.Fields, field => field.Key == "Action");
    }

    /// <summary>Two sections with matching keys must still target the correct assignment and source line.</summary>
    [Fact]
    public void ChangingSectionRetargetsEditsAndNavigation()
    {
        using var model = new StudioViewModel { Mode = 2, Source = "[Files.One]\nSource=A\n[Files.Two]\nSource=B" };
        model.SelectSourceLine(2);
        model.SelectSourceLine(4);
        var field = model.Fields.Single(item => item.Key == "Source");
        field.Value = "C";
        Assert.Equal("A", model.Script!.Get("Files.One", "Source"));
        Assert.Equal("C", model.Script.Get("Files.Two", "Source"));
        var row = 0;
        model.Navigate += (line, _) => row = line;
        field.Navigate.Execute(null);
        Assert.Equal(4, row);
    }
}
