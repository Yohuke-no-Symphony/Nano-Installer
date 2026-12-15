using NanoInstaller.Compiler;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Exercises the layout contract without launching any publishing tools.</summary>
public sealed class LayoutTests
{
    private const string PROJECT = """
        [Setup]
        Id=Sample
        Name=Sample
        EntryPoint=Example.exe
        Version=1.0.0
        [Files.Payload]
        Source=payload
        [Layout]
        Version=2
        Root=Host
        StartPage=Entry
        [Controls.Host]
        Type=PageHost
        Scope=Shared
        [Pages.Entry]
        Type=Custom
        [Controls.Submit]
        Type=Button
        Page=Entry
        Action=Install
        State=Ready
        [Controls.Cancel]
        Type=Button
        Page=Entry
        Action=Cancel
        [Controls.Error]
        Type=ErrorText
        Page=Entry
        State=Failed
        [Controls.Retry]
        Type=Button
        Page=Entry
        State=Failed
        Action=Retry
        [Controls.End]
        Type=Button
        Page=Entry
        State=Finished
        Action=Finish
        """;

    /// <summary>Syntax validation needs no local file and packaging includes only checked UTF-8 resources.</summary>
    [Fact]
    public void LicenseSourcesArePackagedAsLiteralText()
    {
        var root = Directory.CreateTempSubdirectory("nano-license-");
        try
        {
            var text = PROJECT.Replace("Type=Custom", "Type=License\nLicenseFile=LICENSE\nLicenseFile.zh-CN=local.txt") + """

                [Controls.Viewer]
                Type=LicenseViewer
                Page=Entry
                """;
            ProjectCompiler.CompileText(text, root.FullName, scanFiles: false);
            var file = Path.Combine(root.FullName, "LICENSE");
            var localized = Path.Combine(root.FullName, "local.txt");
            Assert.Throws<ScriptException>(() => ProjectTemplates.ReadLayout(text, root.FullName));
            File.WriteAllText(file, "{{Product.Name}}");
            File.WriteAllBytes(localized, [0xff, 0x00]);
            Assert.Throws<ScriptException>(() => ProjectTemplates.ReadLayout(text, root.FullName));
            File.WriteAllText(localized, "中文协议");
            var input = ProjectTemplates.ReadLayout(text, root.FullName);
            var page = Assert.Single(input.Plan.Pages);
            Assert.Equal(2, input.Resources.Count);
            Assert.Equal("{{Product.Name}}", Core.LicenseDocument.Read(input.Resources.Single(
                item => item.TargetPath == page.Get("LicenseFile")).SourcePath));
            Assert.Equal("中文协议", Core.LicenseDocument.Read(input.Resources.Single(
                item => item.TargetPath == page.Get("LicenseFile.zh-CN")).SourcePath));
            Assert.Throws<ScriptException>(() => ProjectTemplates.ReadLayout(text + "\nText=Conflict", root.FullName));
            Assert.Throws<ScriptException>(() => ProjectTemplates.ReadLayout(text.Replace("LicenseFile=LICENSE", ""), root.FullName));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>A single page can present every state without hidden default pages.</summary>
    [Fact]
    public void SinglePageHasNoInjectedControls()
    {
        var input = ProjectCompiler.CompileText(PROJECT, ".", scanFiles: false);
        Assert.Equal(2, input.Plan.SchemaVersion);
        Assert.Single(input.Plan.Pages);
        Assert.Equal(6, input.Plan.Controls.Count);
    }

    /// <summary>Unfinished layouts remain editable but cannot be previewed as interactive installers.</summary>
    [Theory]
    [InlineData("Action=Install", "Action=Next")]
    [InlineData("Action=Retry", "Action=Retry\nVisible=false")]
    [InlineData("State=Finished", "State=Ready")]
    [InlineData("Action=Retry", "Action=Retry\nCondition=false")]
    [InlineData("Action=Cancel", "Action=Cancel\nCondition=false")]
    public void IncompleteFlowOnlyAvailableAtDesignTime(string before, string after)
    {
        var text = PROJECT.Replace(before, after);
        Assert.Equal(2, ProjectCompiler.CompileDesign(text, ".").Plan.SchemaVersion);
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(text, ".", scanFiles: false));
    }

    /// <summary>Optional navigation may lead to another page when the default route is always available.</summary>
    [Fact]
    public void ConditionalGoToHasAnUnconditionalAlternative()
    {
        var text = PROJECT.Replace("\nPage=Entry", "\nPage=Last") + """

            [Pages.Advanced]
            Type=Custom
            [Controls.AdvancedNext]
            Type=Button
            Page=Advanced
            Action=Next
            [Pages.Last]
            Type=Summary
            [Controls.More]
            Type=Button
            Page=Entry
            Action=GoTo
            Target=Advanced
            Condition=Language == 'ja-JP'
            """;
        text = text.Replace("[Controls.Submit]", """
            [Controls.Skip]
            Type=Button
            Page=Entry
            Action=GoTo
            Target=Last
            [Controls.Submit]
            """);
        Assert.Equal(3, ProjectCompiler.CompileText(text, ".", scanFiles: false).Plan.Pages.Count);
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(
            text.Replace("Target=Last", "Target=Last\nCondition=Language == 'zh-CN'"), ".", scanFiles: false));
    }

    /// <summary>Structural failures are reported at their source location.</summary>
    [Theory]
    [InlineData("Version=2", "Version=3")]
    [InlineData("Type=ErrorText", "Type=Summary")]
    [InlineData("Type=Custom", "Type=Custom\n[Computed]\nVisible=true\n[Controls.EntryInput]\nPage=Entry\nType=TextBox\nBinding=Computed.Visible")]
    [InlineData("Scope=Shared", "Scope=Shared\nOnPage=Missing")]
    [InlineData("Page=Entry", "Page=Entry\nOnPage=Entry")]
    [InlineData("Action=Install", "Action=Install\nParent=Submit")]
    [InlineData("Action=Install", "Action=Install\nStyle=Missing")]
    [InlineData("Action=Install", "Action=Install\nOpacity=NaN")]
    [InlineData("Action=Install", "Action=Install\nForeground=invalid")]
    [InlineData("Action=Install", "Action=GoTo\nTarget=Missing")]
    [InlineData("State=Finished", "State=Unknown")]
    [InlineData("Type=Custom", "Type=Custom\nNext=Entry")]
    public void RejectsInvalidLayouts(string before, string after)
    {
        var error = Assert.Throws<ScriptException>(() =>
            ProjectCompiler.CompileText(PROJECT.Replace(before, after), ".", scanFiles: false));
        Assert.True(error.Line > 0);
    }
}
