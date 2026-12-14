using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Exercises the shared expression language through real project compilation.</summary>
public sealed class ExpressionTests
{
    private const string PROJECT = """
        [Setup]
        Id=Demo
        Name=Demo
        Version=1.0.0
        EntryPoint=Demo.exe
        [Files.Main]
        Source=app
        [Variables]
        Count=runtime:int:2
        Flag=runtime:bool:true

        """;

    /// <summary>All branches are validated even when they are not selected at runtime.</summary>
    [Theory]
    [InlineData("[Computed]\nA=if(true, Count, Missing)")]
    [InlineData("[Computed]\nA=if(Count, 'yes', 'no')")]
    [InlineData("[Computed]\nA=if(Flag, 1, 'no')")]
    [InlineData("[Computed]\nA=path('one')")]
    [InlineData("[Computed]\nA=join(1, 'x')")]
    [InlineData("[Computed]\nA=formatBytes('text')")]
    [InlineData("[Computed]\nA=Computed.B\nB=Computed.A")]
    [InlineData("[Computed]\nA=Task.Tools\n[Tasks.Tools]\nCondition=Computed.A")]
    [InlineData("[Components.A]\nCondition=Task.B\n[Tasks.B]\nCondition=Component.A")]
    [InlineData("[Computed]\nX=Disk.HasAvailable\n[Tasks.A]\nCondition=Computed.X")]
    [InlineData("[Actions.A]\nType=Launch\nCondition=Uninstall.Cleanup")]
    [InlineData("[Actions.A]\nType=Launch\nCondition=System.AppData != ''")]
    [InlineData("[Pages.A]\nType=Options\nTitle.ja-JP={{if(Flag, 'x', Missing)}}")]
    [InlineData("[Pages.A]\nType=Options\nTitle={{Flag")]
    [InlineData("[Files.B]\nSource={{Directory}}")]
    [InlineData("[Uninstall]\nCleanupText=Delete\n[UninstallActions.Data]\nType=RemoveDirectory\nRoot=ProductAppData\nTarget=../outside")]
    [InlineData("[Uninstall]\nCleanupText=Delete\n[UninstallActions.Data]\nType=RemoveDirectory\nRoot=AppData\nTarget=.")]
    public void RejectsInvalidExpressions(string extra)
    {
        var error = Assert.Throws<ScriptException>(() => Compile(extra));
        Assert.True(error.Line > 9);
    }

    /// <summary>References are checked inside nested calls and in localized text.</summary>
    [Fact]
    public void CompilesComputedTextAndUninstallRules()
    {
        var plan = Compile("""
            [Computed]
            Install=Flag && Count >= 1
            Label=if(Computed.Install, path(System.AppData, Product.Id), 'off')
            [Pages.A]
            Type=Options
            Title={{Product.Name}} {{Computed.Label}}
            Text.zh-CN={{if(Task.DesktopShortcut, '桌面', if(Computed.Install, '安装', '跳过'))}}
            [Uninstall]
            CleanupText=Delete
            CleanupText.zh-CN=删除
            [UninstallActions.Data]
            Type=RemoveDirectory
            Root=ProductAppData
            Target=.
            Condition=Uninstall.Cleanup && Computed.Install
            """);
        Assert.Equal("Demo", plan.Get("Id"));
    }

    /// <summary>Expression diagnostics identify the failing token inside a localized field.</summary>
    [Fact]
    public void LocatesTemplateError()
    {
        var error = Assert.Throws<ScriptException>(() => Compile("[Pages.A]\nType=Options\nTitle.ja-JP=abc {{Missing}}"));
        Assert.Equal(13, error.Line);
        Assert.Equal(19, error.Column);
    }

    /// <summary>Diagnostic columns point into the original source before build substitutions.</summary>
    [Theory]
    [InlineData("Title=${Prefix} {{Missing}}", "Missing")]
    [InlineData("Title=\"A \"\"tag\"\" ${Prefix} {{Missing}}\"", "Missing")]
    [InlineData("Condition=${Prefix} == 'x'", "${Prefix}")]
    public void LocatesErrorsAfterBuildExpansion(string field, string token)
    {
        var error = Assert.Throws<ScriptException>(() => Compile(
            "Prefix=build:string:VeryLongVariableName\n[Pages.A]\nType=Options\n" + field));
        Assert.Equal(field.IndexOf(token, StringComparison.Ordinal) + 1, error.Column);
    }

    /// <summary>Runtime templates check every branch and only read values in the selected branch.</summary>
    [Fact]
    public void ChecksBeforeRenderingAndReadsOnlySelectedValues()
    {
        var program = new ExpressionProgram(Compile("[Computed]\nSize=formatBytes(Disk.RequiredBytes)"));
        var state = new RuntimeState(program, new(@"C:\Demo", false, false, false, false, "en-US", null, null, null));
        Assert.Equal("{{Flag}} · Demo", state.Render("{{{{Flag}}}} · {{if(Flag, Product.Name, Computed.Size)}}"));
        Assert.Throws<FormatException>(() => state.Render("{{if(Flag, Product.Name, 42)}}"));
        Assert.Throws<FormatException>(() => state.Render("{{if(Flag, Product.Name, Missing)}}"));
        Assert.Equal("Demo", state.Render("{{if(Flag, Product.Name, Computed.Size)}}"));
    }

    /// <summary>Definition order cannot bypass the depth bound or make a serialized plan unloadable.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LimitsForwardAndBackwardDependencies(bool reverse)
    {
        var entries = Enumerable.Range(1, 65).Select(index => index == 65 ? "K65=true" : $"K{index:D2}=Computed.K{index + 1:D2}");
        var source = "[Computed]\n" + string.Join('\n', reverse ? entries.Reverse() : entries);
        var error = Assert.Throws<ScriptException>(() => Compile(source));
        Assert.Equal("Diagnostic.ExpressionCycle", error.Diagnostic?.Key);
    }

    private static InstallPlan Compile(string extra) => ProjectCompiler.CompileText(PROJECT + extra,
        AppContext.BaseDirectory, scanFiles: false).Plan;
}
