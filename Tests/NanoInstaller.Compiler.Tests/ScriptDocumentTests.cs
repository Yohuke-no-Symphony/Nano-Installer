using NanoInstaller.Dsl;
using Xunit;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Verifies source-preserving project edits and stable diagnostics.</summary>
public sealed class ScriptDocumentTests
{
    /// <summary>Clearing an entry while typing preserves the original boundary between the value and its trailing comment.</summary>
    [Theory]
    [InlineData("Value=Directory ; keep")]
    [InlineData("  Value  =  Directory   ; note")]
    [InlineData("Value=Directory;note")]
    [InlineData("Value=Directory  ")]
    public void ReplacingEmptyValuesKeepsWhitespaceInPlace(string entry)
    {
        var source = $"[Computed]\r\n{entry}\r\n";
        var script = ScriptDocument.Parse(source);
        for (var index = 0; index < 3; index++)
        {
            script.Set("Computed", "Value", "");
            Assert.Equal("", script.Get("Computed", "Value", "missing"));
            script.Set("Computed", "Value", "Scope");
            Assert.Equal(source.Replace("Directory", "Scope", StringComparison.Ordinal), script.ToString());
        }
    }

    /// <summary>Editing a single property keeps the source layout and comments.</summary>
    [Fact]
    public void EditsPreserveUnrelatedTextAndLineEndings()
    {
        const string SOURCE = "; header\r\n[Setup] ; app\r\n  Name = \"Original\"   ; unchanged\r\n\r\n[Theme]\r\nAccent=#112233";
        var script = ScriptDocument.Parse(SOURCE);
        Assert.Equal(SOURCE, script.ToString());
        script.Set("setup", "name", "New ; Name");
        Assert.Equal(SOURCE.Replace("Original", "New ; Name"), script.ToString());
        script.Set("Theme", "Logo", @"C:\art\logo.png");
        script.Set("Tasks.Path", "Name", "命令行工具");
        Assert.Equal(@"C:\art\logo.png", script.Get("theme", "logo"));
        Assert.Equal("命令行工具", script.GetValues("Tasks.Path")["Name"]);
        script.Remove("Tasks.Path");
        script.Remove("Theme", "Logo");
        var formatted = script.Format();
        Assert.Equal("New ; Name", ScriptDocument.Parse(formatted).Get("Setup", "Name"));
        Assert.Equal(formatted, ScriptDocument.Parse(formatted).Format());
        Assert.Contains("; unchanged", formatted);
        Assert.DoesNotContain("Tasks.Path", formatted);
        Assert.DoesNotContain("Logo", formatted);
    }

    /// <summary>Malformed input reports its exact source location.</summary>
    [Theory]
    [InlineData("[Setup]\nName=a\n  name=b", 3, 3)]
    [InlineData("[Files.App]\n[files.APP]", 2, 1)]
    [InlineData("; comment\n Broken", 2, 2)]
    [InlineData("[Setup]\nName=\"unterminated", 2, 6)]
    public void ReportsLocation(string script, int line, int column)
    {
        var error = Assert.Throws<ScriptException>(() => ScriptDocument.Parse(script));
        Assert.Equal(line, error.Line);
        Assert.Equal(column, error.Column);
    }
}
