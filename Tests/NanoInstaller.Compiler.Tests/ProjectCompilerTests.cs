using NanoInstaller.Core;
using NanoInstaller.Dsl;
using Xunit;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Checks project semantics, payload safety and the shipped example projects.</summary>
public sealed class ProjectCompilerTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("nano-compile-").FullName;

    private const string PROJECT = """
        [Setup]
        Id=Demo
        Name=Demo
        Version=1.0.0
        FileVersion=1.0.0.1
        EntryPoint=Demo.exe

        [Files.Main]
        Source=app
        """;

    /// <summary>Removes all payload fixtures.</summary>
    public void Dispose()
    {
        Directory.Delete(root, true);
    }

    /// <summary>Variables are typed, resolved across references and overridden by explicit defines.</summary>
    [Fact]
    public void ResolvesDefinesAndRuntimeTypes()
    {
        var input = ProjectCompiler.CompileText(PROJECT + """

            [Variables]
            Name=build:string:Demo-${Flavor}
            Flavor=preview
            Count=runtime:int:2
            Launch=runtime:bool:true

            [Output]
            FileName=${Name}.exe

            [Actions.Start]
            Type=Launch
            Condition=Launch && Count != 0
            """, root, new Dictionary<string, string> { ["Flavor"] = "release" }, false);
        Assert.Equal("Demo-release.exe", input.Plan.Output["FileName"]);
        Assert.Equal("int", input.Plan.VariableTypes["Count"]);
        Assert.DoesNotContain("Name", input.Plan.Variables.Keys);
        Assert.True(ConditionEvaluator.Evaluate(input.Plan.Actions.Single().Get("Condition"), input.Plan.Variables));
    }

    /// <summary>Invalid references and unsafe paths fail before files are opened.</summary>
    [Theory]
    [InlineData("[Variables]\nA=${B}\nB=${A}")]
    [InlineData("[Variables]\nA=runtime:bool:banana")]
    [InlineData("[Theme]\nAccent=${Missing}")]
    [InlineData("[Directories.Temp]\nPath=../outside")]
    [InlineData("[Directories.Temp]\nPath=aux.txt")]
    [InlineData("[Directories.Temp]\nPath=bad:stream")]
    [InlineData("[Directories.Temp]\nPath=app\nComponent=Missing")]
    [InlineData("[Controls.X]\nPage=missing\nType=Text")]
    [InlineData("[Pages.A]\nType=Options\n[Controls.X]\nPage=A\nType=Text\nParent=Y\n[Controls.Y]\nPage=A\nType=Grid\nParent=X")]
    [InlineData("[Actions.Run]\nType=Shell")]
    [InlineData("[Actions.Run]\nType=Launch\nCondition=Task.Undefined")]
    [InlineData("[Tasks.Name]\nSelected=sometimes")]
    [InlineData("[Registry.Key]\nKey=HKEY_LOCAL_MACHINE\\Bad")]
    [InlineData("[Output]\nFileName=../bad.exe")]
    [InlineData("[Output]\nCompressionLevel=10")]
    [InlineData("[Signing]\nThumbprint=1234")]
    [InlineData("[Shortcuts.App]\nLocation=Desktop\nName=App\nTarget=../untrusted.exe")]
    [InlineData("[Registry.App]\nKey=Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\App\nName=Path")]
    [InlineData("[Languages]\nSupported=en-US\nDefault=zh-CN")]
    [InlineData("[Files.Unsafe]\nSource=app\nInclude=../*")]
    [InlineData("[Tasks.DesktopShortcut]\nName=Invalid")]
    [InlineData("[Actions.Path]\nType=AddToPath\nArguments=x")]
    [InlineData("[Environment.Cli]\nType=AddToPath\nTarget=../outside")]
    [InlineData("[Environment.Cli]\nType=Launch")]
    [InlineData("[FileAssociations.Project]\nExtension=*.app")]
    [InlineData("[FileAssociations.Project]\nExtension=.app\nTarget=demo.txt")]
    [InlineData("[FileAssociations.Project]\nExtension=.app\n[FileAssociations.Second]\nExtension=.APP")]
    [InlineData("[Shortcuts.App]\nLocation=Desktop\nName=App\nWorkingDirectory=../escape")]
    [InlineData("[Shortcuts.App]\nLocation=Desktop\nName=App\nIcon=payload.png")]
    [InlineData("[Shortcuts.App]\nLocation=Desktop\nName=App\nIconIndex=-1")]
    [InlineData("[Unknown]\nX=1")]
    public void RejectsMalformedProjects(string extra)
    {
        var error = Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT + "\n" + extra, root, scanFiles: false));
        Assert.True(error.Line > 1);
    }

    /// <summary>The compiler verifies the tag, product and Windows file versions together.</summary>
    [Theory]
    [InlineData("Version=1.0.0", "Version=1.a")]
    [InlineData("FileVersion=1.0.0.1", "FileVersion=1.0.0.65536")]
    [InlineData("Version=1.0.0", "Version=1.0.0\nTag=rel/stable/2.0.0.1")]
    [InlineData("EntryPoint=Demo.exe", "EntryPoint=C:\\Demo.exe")]
    public void RejectsInvalidSetup(string original, string replacement)
    {
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT.Replace(original, replacement), root, scanFiles: false));
    }

    /// <summary>Recursive includes, excludes and explicit directories share one canonical namespace.</summary>
    [Fact]
    public void ScansDeterministicPayloadAndRequiresMatches()
    {
        Write("app/Demo.exe");
        Write("app/lang/en.json");
        Write("app/lang/dev.json");
        Write("app/logs/a.pdb");
        var text = PROJECT + """

            Include=**/*.exe,**/*.json
            Exclude=**/dev.*
            Required=Demo.exe,lang/*.json

            [Directories.Empty]
            Path=cache
            """;
        var result = ProjectCompiler.CompileText(text, root);
        Assert.Equal(["Demo.exe", "lang/en.json"], result.Files.Select(x => x.TargetPath).ToArray());
        Assert.Equal("cache", Assert.Single(result.Plan.Directories).Get("Path"));
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(text.Replace("lang/*.json", "missing.txt"), root));
    }

    /// <summary>Shell metadata is limited to declared files and folders, with PATH sharing the existing action format.</summary>
    [Fact]
    public void CompilesWindowsIntegration()
    {
        Write("app/Demo.exe");
        Write("app/tools/Logo.ico");
        var project = PROJECT + """

            [Tasks.AddToPath]
            Selected=false
            [Environment.Cli]
            Type=AddToPath
            Target=tools
            Condition=Task.AddToPath
            [FileAssociations.Document]
            Extension=.demo
            Icon=tools/Logo.ico
            [Shortcuts.Start]
            Location=StartMenu
            Name=Demo
            Icon=Demo.exe
            IconIndex=0
            WorkingDirectory=tools
            """;
        var input = ProjectCompiler.CompileText(project, root);
        Assert.Equal(".demo", Assert.Single(input.Plan.FileAssociations).Get("Extension"));
        Assert.Equal("Task.AddToPath", Assert.Single(input.Plan.Actions).Get("Condition"));
        foreach (var value in new[] { "tools/Logo.ico", "WorkingDirectory=tools", "Target=tools" })
        {
            var broken = project.Replace(value, value.Replace("tools", "absent"));
            Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(broken, root));
        }
    }

    /// <summary>Windows names must remain unique even on case-sensitive build hosts.</summary>
    [Theory]
    [InlineData("[Files.Second]\nSource=app\nTarget=.\nInclude=Demo.exe")]
    [InlineData("[Directories.Second]\nPath=DEMO.EXE/sub")]
    [InlineData("[Files.Second]\nSource=app\nTarget=../escape")]
    public void RejectsAmbiguousPayload(string extra)
    {
        Write("app/Demo.exe");
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT + "\n" + extra, root));
    }

    /// <summary>Scanning never follows payload reparse points, even when they point outside the source.</summary>
    [Fact]
    public void RejectsLinkedFiles()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        Write("app/Demo.exe");
        Write("outside.txt");
        File.CreateSymbolicLink(Path.Combine(root, "app", "link.txt"), Path.Combine(root, "outside.txt"));
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT, root));
    }

    /// <summary>Reserved host files cannot be shadowed by payload content.</summary>
    [Theory]
    [InlineData("Uninstall.exe")]
    [InlineData(".nano-install.json")]
    [InlineData(".NANO-TRANSACTION/conflict")]
    [InlineData("install-state.ini")]
    public void ProtectsInstallerFiles(string reserved)
    {
        Write("app/Demo.exe");
        Write("app/" + reserved);
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT, root));
    }

    /// <summary>The condition language accepts declared values and rejects unknown names or executable expressions.</summary>
    [Fact]
    public void EvaluatesConditionsWithoutExecutingCode()
    {
        Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Scope"] = "CurrentUser", ["Task.Path"] = "true", ["Count"] = "2"
        };
        Assert.True(ConditionEvaluator.Evaluate("scope == 'CurrentUser' && (Task.Path || !true) && Count >= 2", variables));
        Assert.False(ConditionEvaluator.Evaluate("!Task.Path || Scope == 'AllUsers'", variables));
        Assert.Throws<FormatException>(() => ConditionEvaluator.Evaluate("true || Missing", variables));
        Assert.Throws<FormatException>(() => ConditionEvaluator.Evaluate("Run('x')", variables));
    }

    /// <summary>For every shipped project, compile both a preview and a complete synthetic payload.</summary>
    [Theory]
    [InlineData("examples/AegiNext.nsiw", "aegi-next.exe", "AegiNext")]
    [InlineData("examples/DanmuNeo.nsiw", "Yohuke.DanmuNeo.exe", "Yohuke.DanmuNeo")]
    [InlineData("examples/DanmuPanel.nsiw", "Yohuke.DanmuPanel.exe", "Yohuke.DanmuPanel")]
    [InlineData("examples/NanoInstaller.nsiw", "NanoInstaller.Studio.exe", "NanoInstaller")]
    [InlineData("templates/Default.nsiw", "MyApp.exe", "MyApp")]
    public void CompilesExamples(string file, string exe, string id)
    {
        var path = Path.GetFullPath(file, Path.GetFullPath("../../../../../", AppContext.BaseDirectory));
        var preview = ProjectCompiler.Compile(path, scanFiles: false);
        Assert.Equal(id, preview.Plan.Get("Id"));
        Assert.Equal(exe, preview.Plan.Get("EntryPoint"));
        Assert.Equal(id == "AegiNext" ? 6 : 5, preview.Plan.Pages.Count);
        foreach (var item in new[] { exe, "aegn-exporter.exe", "aegnc.exe", "aegn-mcp.exe", "cli/nano-installer.exe" })
        {
            Write("payload/" + item);
        }
        Write("icon.ico");
        Write("logo.png");
        Write("LICENSE");
        Directory.CreateDirectory(Path.Combine(root, "payload", "empty"));
        var result = ProjectCompiler.Compile(path, new Dictionary<string, string>
        {
            ["Payload"] = Path.Combine(root, "payload"),
            ["Icon"] = Path.Combine(root, "icon.ico"),
            ["Logo"] = Path.Combine(root, "logo.png"),
            ["License"] = Path.Combine(root, "LICENSE"),
            ["Tag"] = "rel/beta/2.1.0.4",
            ["ProductVersion"] = "2.1.0-beta.4",
            ["FileVersion"] = "2.1.0.101"
        });
        Assert.Equal("empty", Assert.Single(result.Plan.Directories).Get("Path"));
        Assert.Equal(5, result.Files.Count);
        Assert.Equal("2.1.0-beta.4", result.Plan.Get("Version"));
        Assert.Equal("2.1.0.101", result.Plan.Get("FileVersion"));
        Assert.Empty(result.Plan.Files);
        if (id == "AegiNext")
        {
            var license = Assert.Single(result.Plan.Pages, page => page.Get("Type") == "License");
            Assert.Contains(result.Resources, file => file.TargetPath == license.Get("LicenseFile"));
            Assert.Equal(2, result.Resources.Count);
            Assert.Equal(".aeginext", Assert.Single(result.Plan.FileAssociations).Get("Extension"));
            Assert.Equal("AddToPath", Assert.Single(result.Plan.Actions).Get("Type"));
            Assert.All(result.Plan.Tasks, task => Assert.Equal("false", task.Get("Selected")));
        }
        else if (id == "NanoInstaller")
        {
            Assert.StartsWith("branding/", Assert.Single(result.Resources).TargetPath);
        }
    }

    private void Write(string file)
    {
        var path = Path.Combine(root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "fixture");
    }
}
