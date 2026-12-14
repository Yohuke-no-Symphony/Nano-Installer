using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio.Tests;

/// <summary>Protects lossless v1 upgrades and explicit v2 navigation semantics.</summary>
public sealed class LegacyLayoutConverterTests
{
    private static string Legacy => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "templates", "Legacy.nsiw"));

    /// <summary>Text bindings and their dependencies still follow selections after conversion and template export.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextBindingsFollowLegacySelectionsAfterLayoutExport(bool selected)
    {
        var source = ScriptDocument.Parse(Legacy);
        source.Set("Variables", "ShowTools", "runtime:bool:true");
        source.Set("Computed", "ToolsVisible", "ShowTools");
        source.Set("Computed", "AllUsers", "false");
        source.Set("Components.Tools", "Condition", "Computed.ToolsVisible");
        source.Set("Tasks.Update", "Condition", "Component.Tools");
        string[] bindings = ["Task.Update", "Component.Tools", "Task.DesktopShortcut", "LaunchApplication",
            "DesktopShortcut", "StartMenuShortcut", "AllUsers", "AllUsers"];
        for (var index = 0; index < bindings.Length; index++)
        {
            var section = "Controls.Value" + index;
            source.Set(section, "Page", "Summary");
            source.Set(section, "Type", "Text");
            source.Set(section, "Binding", bindings[index]);
            source.Set(section, "Text.zh-CN", "fallback");
        }
        var converted = LegacyLayoutConverter.Convert(source.ToString());
        Assert.Equal("false", ScriptDocument.Parse(converted).Get("Computed", "AllUsers"));
        var layout = ProjectTemplates.ReadLayout(converted, AppContext.BaseDirectory);
        var copy = LayoutTemplateStore.MakeProject(layout.Plan, "assets");
        var plan = ProjectCompiler.CompileText(copy.ToString(), AppContext.BaseDirectory, scanFiles: false).Plan;
        var state = new RuntimeState(new(plan), new("App", selected, selected, !selected, selected, "zh-CN",
            selected ? ["Tools"] : [], ["Update"], null));
        Assert.Equal("true", plan.Variables["ShowTools"]);
        Assert.Equal("ShowTools", plan.Computed["ToolsVisible"]);
        for (var index = 0; index < bindings.Length; index++)
        {
            var section = "Controls.Value" + index;
            Assert.Equal("fallback", copy.Get(section, "Text.zh-CN"));
            var expected = bindings[index] == "StartMenuShortcut" ? !selected : selected;
            Assert.Equal(expected.ToString(), state.Get(copy.Get(section, "Binding")));
        }
        Assert.Equal(copy.Get("Controls.Value6", "Binding"), copy.Get("Controls.Value7", "Binding"));
    }

    /// <summary>A normal legacy wizard upgrades exactly once and keeps its metadata and translations.</summary>
    [Fact]
    public void ConvertsStandardWizardAndLeavesV2Unchanged()
    {
        var converted = LegacyLayoutConverter.Convert(Legacy);
        var plan = ProjectCompiler.CompileText(converted, AppContext.BaseDirectory, scanFiles: false).Plan;
        Assert.Equal(2, plan.SchemaVersion);
        Assert.Equal("Welcome", plan.Layout["StartPage"]);
        Assert.Equal(5, plan.Pages.Count);
        Assert.Equal("My App", plan.Get("Name"));
        Assert.Equal("My App", plan.Get("DirectoryName"));
        Assert.Equal("Install My App", plan.Pages.Single(page => page.Id == "Welcome").Get("Title"));
        Assert.Single(plan.Controls, item => item.Get("Type") == "PageHost");
        Assert.Contains(plan.Controls, item => item.Get("Action") == "Install" && item.Get("Page") == "Summary");
        Assert.Contains(plan.Controls, item => item.Get("Type") == "DirectoryPicker");
        Assert.Equal(converted, LegacyLayoutConverter.Convert(converted));
    }

    /// <summary>Original page text, comments and positions survive even when existing IDs conflict with the template.</summary>
    [Fact]
    public void PreservesCustomControlsLicenseAndCommentsWithoutIdCollisions()
    {
        var source = Legacy.TrimEnd() + "\n\n" + """
            ; customer-owned note
            [Pages.Terms]
            Type=License
            Order=1000 ; last page before the old summary
            Text="Terms; license"
            Text.zh-CN=Legal CN

            [Controls.Shell]
            Type=Grid
            Page=Terms
            X=41 ; original coordinate
            Y=32
            Height=140

            [Controls.RowA]
            Type=Text
            Page=Terms
            Parent=Shell
            Text=A

            [Controls.RowB]
            Type=Text
            Page=Terms
            Parent=Shell
            Text=B

            [Controls.WelcomeProceed]
            Page=Welcome
            Type=Button
            Text=Proceed
            """;
        var converted = LegacyLayoutConverter.Convert(source);
        var script = ScriptDocument.Parse(converted);
        var plan = ProjectCompiler.CompileText(converted, AppContext.BaseDirectory, scanFiles: false).Plan;
        Assert.Contains("; customer-owned note", converted);
        Assert.Contains("X=41 ; original coordinate", converted);
        Assert.Contains("; last page before the old summary", converted);
        Assert.Equal("Legal CN", script.Get("Pages.Terms", "Text.zh-CN"));
        Assert.Equal("Terms; license", script.Get("Pages.Terms", "Text"));
        Assert.NotEqual("Shell", plan.Layout["Root"]);
        Assert.Equal("32", script.Get("Controls.Shell", "Y"));
        Assert.Equal("Shell", script.Get("Controls.RowB", "Parent"));
        Assert.Equal("1", script.Get("Controls.RowB", "Row"));
        Assert.Equal("Next", script.Get("Controls.WelcomeProceed", "Action"));
        var canvas = script.Get("Controls.Shell", "Parent");
        Assert.Equal("Canvas", script.Get("Controls." + canvas, "Type"));
        Assert.Contains(plan.Controls, item => item.Get("Page") == "Terms" && item.Get("Type") == "LicenseViewer");
        Assert.True(int.Parse(script.Get("Pages.Terms", "Order")) < int.Parse(script.Get("Pages.Summary", "Order")));
    }

    /// <summary>The implicit v1 stages become selectable source sections even when the script declares no pages.</summary>
    [Fact]
    public void MaterializesImplicitStages()
    {
        var script = ScriptDocument.Parse(Legacy);
        foreach (var page in script.Sections.Where(section => section.StartsWith("Pages.", StringComparison.Ordinal)))
        {
            script.Remove(page);
        }
        var result = LegacyLayoutConverter.Convert(script.ToString());
        var plan = ProjectCompiler.CompileText(result, AppContext.BaseDirectory, scanFiles: false).Plan;
        Assert.Equal(["Welcome", "Options", "Summary", "Progress", "Finish"],
            plan.Pages.OrderBy(page => int.Parse(page.Get("Order"))).Select(page => page.Get("Type")));
    }

    /// <summary>Existing nonstandard page IDs and optional stages keep their meaning.</summary>
    [Fact]
    public void KeepsCustomPageNamesAndConditionalOptions()
    {
        var source = Legacy.Replace("[Pages.Welcome]", "[Pages.Greeting]", StringComparison.Ordinal)
            .Replace("Type=Options", "Type=Options\nCondition=false", StringComparison.Ordinal)
            .Replace("Type=Progress", "Type=Progress\nCondition=false ; ignored in v1", StringComparison.Ordinal);
        var result = LegacyLayoutConverter.Convert(source);
        var plan = ProjectCompiler.CompileText(result, AppContext.BaseDirectory, scanFiles: false).Plan;
        Assert.Equal("Greeting", plan.Layout["StartPage"]);
        Assert.Equal("false", plan.Pages.Single(page => page.Id == "Options").Get("Condition"));
        Assert.Contains("ignored in v1", result);
        Assert.Empty(plan.Pages.Single(page => page.Id == "Progress").Get("Condition"));
    }
}
