using NanoInstaller.Dsl;
using Xunit;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Validates system integration declarations independently of the Windows registry.</summary>
public sealed class IntegrationProjectTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("Nano integration ");

    private const string PROJECT = """
        [Setup]
        Id=Demo
        Name=Demo
        Version=1.0.0
        FileVersion=1.0.0.0
        EntryPoint=Demo.exe

        [Files.Main]
        Source=app

        """;

    /// <summary>Named values share task and component selection with other actions.</summary>
    [Fact]
    public void CompilesNamedVariables()
    {
        var input = ProjectCompiler.CompileText(PROJECT + """
            [Tasks.Cli]
            Selected=false
            [Environment.Home]
            Type=SetVariable
            Name=APP_HOME
            Value={app}\{scope}
            Condition=Task.Cli
            """, root.FullName, scanFiles: false);
        var item = Assert.Single(input.Plan.Actions);
        Assert.Equal("APP_HOME", item.Get("Name"));
        Assert.Equal(@"{app}\{scope}", item.Get("Value"));
        Assert.Equal("Task.Cli", item.Get("Condition"));
    }

    /// <summary>Ambiguous actions and unsafe detection or execution settings fail before file scanning.</summary>
    [Theory]
    [InlineData("[Environment.Home]\nType=SetVariable\nName=Path\nValue=foo")]
    [InlineData("[Environment.Home]\nType=SetVariable\nName=1invalid\nValue=foo")]
    [InlineData("[Environment.Home]\nType=SetVariable\nName=HOME")]
    [InlineData("[Environment.Home]\nType=SetVariable\nName=HOME\nValue=x\nTarget=bin")]
    [InlineData("[Environment.Home]\nType=AddToPath\nName=HOME")]
    [InlineData("[Environment.Home]\nType=SetVariable\nName=HOME\nValue=x\n[Environment.Other]\nType=SetVariable\nName=home\nValue=y")]
    [InlineData("[Environment.Home]\nType=SetVariable\nName=HOME\nValue=x\n[Actions.home]\nType=Launch")]
    [InlineData("[Prerequisites.Setup]\nSource=test.cmd")]
    [InlineData("[Prerequisites.Setup]\nSource=test.msi\nArguments=/uninstall")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nRequireAdmin=yes")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nDetectHive=HKCR\nDetectKey=Software\\Test")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nDetectKey=HKLM\\Software\\Test")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nDetectKey=Software\\..\\Test")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nDetectValue=Version")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nDetectKey=Software\\Test\nMinVersion=1.0")]
    [InlineData("[Prerequisites.Setup]\nSource=test.exe\nDetectKey=Software\\Test\nDetectValue=Version\nMinVersion=xyz")]
    public void RejectsInvalidIntegration(string extra)
    {
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT + extra, root.FullName, scanFiles: false));
    }

    /// <summary>Installers with duplicate source names stay outside the product and its branding.</summary>
    [Fact]
    public void PrerequisitesAreSeparateFromThePayload()
    {
        var app = root.CreateSubdirectory("app");
        File.WriteAllText(Path.Combine(app.FullName, "Demo.exe"), "demo");
        var project = PROJECT + """
            [Prerequisites.Runtime]
            Source=a/runtime.EXE
            RequireAdmin=true
            Arguments=/quiet /norestart
            DetectHive=HKLM
            DetectKey=Software\Demo\Runtime
            DetectValue=Version
            MinVersion=2.1
            [Prerequisites.Second]
            Source=b/runtime.exe
            [Prerequisites.Package]
            Source=runtime.msi
            """;
        foreach (var name in new[] { "a", "b" })
        {
            var path = root.CreateSubdirectory(name);
            File.WriteAllText(Path.Combine(path.FullName, name == "a" ? "runtime.EXE" : "runtime.exe"), name);
        }
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(project, root.FullName));
        File.WriteAllText(Path.Combine(root.FullName, "runtime.msi"), "msi");
        var input = ProjectCompiler.CompileText(project, root.FullName);
        Assert.Equal("Demo.exe", Assert.Single(input.Files).TargetPath);
        Assert.Empty(input.Resources);
        Assert.Equal(["0000.exe", "0001.exe", "0002.msi"], input.Prerequisites.Select(item => item.TargetPath));
        Assert.Equal(input.Prerequisites.Select(item => item.TargetPath), input.Plan.Prerequisites.Select(item => item.Get("Source")));
        Assert.Equal("/quiet /norestart", input.Plan.Prerequisites[0].Get("Arguments"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        root.Delete(true);
    }
}
