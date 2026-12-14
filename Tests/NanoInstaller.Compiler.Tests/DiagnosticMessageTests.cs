using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Verifies translatable diagnostics without changing the existing CLI error contract.</summary>
public sealed class DiagnosticMessageTests
{
    /// <summary>Duplicate keys preserve spelling, positional parameters and the original source location.</summary>
    [Fact]
    public void ParseErrorPreservesArgumentsAndLocation()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptDocument.Parse("[Setup]\nName=First\nname=Second"));
        var message = Assert.IsType<DiagnosticMessage>(DiagnosticMessage.From(error));
        Assert.Equal("Diagnostic.DuplicateKey", message.Key);
        Assert.Equal(new object[] { "name", "Setup" }, message.Arguments);
        Assert.Equal("3:1 [NS103] Duplicate key 'name' in [Setup].", error.Message);
        Assert.Equal(error.Detail, message.Format(message.English));
        Assert.Equal("[Setup] 中的键 name 重复。", message.Format(string.Format("[{1}] 中的键 {0} 重复。", message.Arguments)));
    }

    /// <summary>One error number can describe different problems and retain the section and key of each.</summary>
    [Fact]
    public void SharedCodeKeepsDistinctKeys()
    {
        var unknown = CompileFailure("[Setup]\nBadField=text");
        var modern = CompileFailure("[Controls.Example]\nVisible=false");
        Assert.Equal("NS221", unknown.Code);
        Assert.Equal(unknown.Code, modern.Code);
        var first = Assert.IsType<DiagnosticMessage>(DiagnosticMessage.From(unknown));
        var second = Assert.IsType<DiagnosticMessage>(DiagnosticMessage.From(modern));
        Assert.NotEqual(first.Key, second.Key);
        Assert.Equal("[Setup] BadField", first.Context);
        Assert.Equal("[Controls.Example] Visible", second.Context);
        Assert.Equal("[Setup] BadField: 未知属性。", first.Format("未知属性。"));
        Assert.Equal("2:10 [NS221] [Setup] BadField: Unknown property.", unknown.Message);
        Assert.Equal(modern.Detail, second.Format(second.English));
    }

    /// <summary>Wrapping an expression error attaches source context without losing the condition column.</summary>
    [Fact]
    public void NestedDiagnosticRetainsItsDetails()
    {
        var error = CompileFailure("""
            [Setup]
            Id=Demo
            Name=Demo
            Version=1.0.0
            EntryPoint=Demo.exe
            [Files.Demo]
            Source=app
            Condition=Missing
            """);
        var message = Assert.IsType<DiagnosticMessage>(DiagnosticMessage.From(error));
        var original = Assert.IsType<FormatException>(error.InnerException);
        Assert.Equal("NS240", error.Code);
        Assert.Equal(DiagnosticMessage.From(original)!.Key, message.Key);
        Assert.Equal(new object[] { "Missing", 8 }, message.Arguments);
        Assert.Equal("[Files.Demo] Condition: Unknown variable 'Missing' at column 8.", message.Format(message.English));
        Assert.Equal(error.Detail, message.Format(message.English));
        Assert.Null(DiagnosticMessage.From(new IOException("System error")));
    }

    private static ScriptException CompileFailure(string source) =>
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(source, AppContext.BaseDirectory, scanFiles: false));
}
