using NanoInstaller.Dsl;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks completion against the original source and caret without a UI dispatcher.</summary>
public sealed class SourceCompletionProviderTests
{
    /// <summary>Completing inside a token keeps its delimiters, indentation and surrounding text intact.</summary>
    [Theory]
    [InlineData("[Se|t] ; section", "[Setup]", "[Setup] ; section")]
    [InlineData("[Se|t  ] ; section", "[Setup]", "[Setup] ; section")]
    [InlineData("[Fi|es.Application]", "[Files.Application]", "[Files.Application]")]
    [InlineData("[Setup]\rScope=Cu|", "CurrentUser", "[Setup]\rScope=CurrentUser")]
    [InlineData("[Setup]\r\n  Sc|pe = AllUsers ; note\r\n", "Scope", "[Setup]\r\n  Scope = AllUsers ; note\r\n")]
    [InlineData("[Setup]\nscope=Cu|rent ; note", "CurrentUser", "[Setup]\nscope=CurrentUser ; note")]
    [InlineData("[Setup]\nDesktopShortcut=|", "true", "[Setup]\nDesktopShortcut=true")]
    public void ReplacesOnlyTheCurrentToken(string marked, string candidate, string expected)
    {
        var result = Complete(marked);
        Assert.Contains(candidate, result.Items);
        Assert.Equal(expected, result.Source[..result.Start] + candidate + result.Source[result.End..]);
    }

    /// <summary>A comment containing an equals sign or a separate broken line cannot hide a missing assignment.</summary>
    [Theory]
    [InlineData("[Setup]\nSc| ; note=A")]
    [InlineData("[Theme]\nbroken\n[Setup]\nSc|")]
    public void RecoversTheNearestSectionForPartialKeys(string marked)
    {
        var result = Complete(marked, incomplete: true);
        Assert.Contains("Scope=", result.Items);
        Assert.Equal("Sc", result.Source[result.Start..result.End]);
    }

    /// <summary>Suggestions resolve current project identifiers and runtime bindings.</summary>
    [Theory]
    [InlineData("Page=We|", "Welcome")]
    [InlineData("Page=Welcome\nParent=Pa|", "Panel")]
    [InlineData("Style=Ac|", "Accent")]
    [InlineData("Binding=Us|", "UserName")]
    public void ResolvesProjectReferences(string field, string expected)
    {
        const string prefix = "[Layout]\nVersion=2\n[Variables]\nUserName=runtime:string:\n[Styles.Accent]\n" +
            "[Pages.Welcome]\n[Controls.Panel]\nType=Grid\nPage=Welcome\n[Controls.Label]\nType=Text\n";
        Assert.Contains(expected, Complete(prefix + field).Items);
    }

    /// <summary>Reusing a singleton section or a locale elsewhere in the list would break the project.</summary>
    [Fact]
    public void SkipsDuplicateSectionsAndLocales()
    {
        var sections = Complete("[setup]\n[S|", incomplete: true);
        Assert.Contains("[Signing]", sections.Items);
        Assert.DoesNotContain("[Setup]", sections.Items);
        var locales = Complete("[Languages]\nSupported=zh-CN, |,ja-JP");
        Assert.Equal("en-US", Assert.Single(locales.Items));
    }

    /// <summary>A partially entered field still uses the layout version and control type.</summary>
    [Fact]
    public void FiltersIncompleteFieldsByLayoutAndType()
    {
        const string grid = "[Controls.Main]\r\nType=Grid\r\n  co|";
        const string layout = "[Layout]\r\nVersion=2\r\n";
        var legacy = Complete(grid, incomplete: true);
        Assert.Contains("Condition=", legacy.Items);
        Assert.DoesNotContain("Columns=", legacy.Items);
        Assert.Contains("Columns=", Complete(layout + grid, incomplete: true).Items);
        Assert.DoesNotContain("Columns=", Complete(layout + "[Controls.Label]\nType=Text\nco|", incomplete: true).Items);
    }

    /// <summary>Variable expansion uses only build variables, even inside a quoted value containing a semicolon.</summary>
    [Fact]
    public void ExpandsBuildVariablesWithoutOverwritingTheValue()
    {
        const string prefix = "[Variables]\nProductVersion=build:string:1.0\nProductId=Demo\nPrompt=runtime:bool:true\n[Setup]\n";
        Assert.Contains("${ProductVersion}", Complete(prefix + "Version=${Pr|").Items);
        var result = Complete(prefix + "Name=\"Demo; ${Pr|x} beta\" ; note");
        Assert.Contains("${ProductVersion}", result.Items);
        Assert.Contains("${ProductId}", result.Items);
        Assert.DoesNotContain("${Prompt}", result.Items);
        Assert.Equal("${Prx}", result.Source[result.Start..result.End]);
        var defaults = Complete("[Variables]\nProductId=Demo\nProductVersion=build:string:${Pr|");
        Assert.Equal("${ProductId}", Assert.Single(defaults.Items));
    }

    /// <summary>Manual completion on a blank line skips keys already in the current section.</summary>
    [Fact]
    public void SkipsAssignedFieldsRegardlessOfCase()
    {
        var result = Complete("[Setup]\nname=Demo\n|", explicitRequest: true);
        Assert.Contains("Scope=", result.Items);
        Assert.DoesNotContain("Name=", result.Items);
    }

    /// <summary>Comments and fully typed options leave ordinary typing and Enter alone.</summary>
    [Theory]
    [InlineData("[Setup]\n; Scope=", true)]
    [InlineData("[Setup]\n# Scope=", true)]
    [InlineData("[Variables]\nApp=Demo\n[Setup]\nName=Demo ; ${Ap", true)]
    [InlineData("[Setup]", false)]
    [InlineData("[Setup]\nScope=CurrentUser", false)]
    public void SuppressesUnnecessarySuggestions(string source, bool explicitRequest)
    {
        Assert.Null(SourceCompletionProvider.Complete(source, source.Length, ScriptDocument.Parse(source), explicitRequest));
    }

    private static SourceCompletionResult Complete(string marked, bool incomplete = false, bool explicitRequest = false)
    {
        var caret = marked.IndexOf('|');
        var source = marked.Remove(caret, 1);
        var script = incomplete ? null : ScriptDocument.Parse(source);
        var result = Assert.IsType<SourceCompletionResult>(SourceCompletionProvider.Complete(source, caret, script, explicitRequest));
        Assert.Equal(source, result.Source);
        Assert.Equal(caret, result.Caret);
        return result;
    }
}
