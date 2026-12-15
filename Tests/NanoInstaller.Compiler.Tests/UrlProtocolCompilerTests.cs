using NanoInstaller.Dsl;
using Xunit;

namespace NanoInstaller.Compiler.Tests;

/// <summary>Validates custom URI declarations before any Windows registration is attempted.</summary>
public sealed class UrlProtocolCompilerTests
{
    private const string PROJECT = """
        [Setup]
        Id=Demo
        Name=Demo
        Version=1.0.0
        EntryPoint=Demo.exe
        [Files.Main]
        Source=app
        [UrlProtocols.Links]
        Scheme=Demo+test.1
        """;

    /// <summary>Protocol names must distinguish a custom URI from a drive, built-in handler or command.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("C")]
    [InlineData("123app")]
    [InlineData("app:")]
    [InlineData("app://example")]
    [InlineData("app\\shell")]
    [InlineData("app_test")]
    [InlineData("app test")]
    [InlineData("app.")]
    [InlineData("应用名称")]
    [InlineData("HTTP")]
    [InlineData("https")]
    [InlineData("MaIlTo")]
    [InlineData("ms-settings")]
    [InlineData("file")]
    [InlineData("exefile")]
    [InlineData("shell")]
    [InlineData("javascript")]
    [InlineData("Windows.Test")]
    public void RejectsReservedOrInvalidNames(string scheme)
    {
        var source = PROJECT.Replace("Demo+test.1", scheme);
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(source, ".", scanFiles: false));
    }

    /// <summary>Handlers must be unique, use declared selections and only point to packaged resources.</summary>
    [Theory]
    [InlineData("Target=Demo.dll")]
    [InlineData("Target=Uninstall.exe")]
    [InlineData("Target=folder/%1.exe")]
    [InlineData("Arguments=--exec")]
    [InlineData("Component=Unknown")]
    [InlineData("Condition=Task.Unknown")]
    [InlineData("Icon=app.png")]
    [InlineData("IconIndex=-1")]
    [InlineData("[UrlProtocols.More]\nScheme=demo+TEST.1")]
    [InlineData("[Registry.Override]\nKey=Software\\Classes\\DEMO+test.1\\shell\nName=Verb")]
    [InlineData("[Registry.Override]\nKey=Software\\Microsoft\\Windows\\Shell\\Associations\\UrlAssociations\\demo+test.1\\UserChoice\nName=ProgId")]
    [InlineData("[UrlProtocols.More]\nScheme=demo.document\n[FileAssociations.Document]\nExtension=.doc")]
    [InlineData("[FileAssociations.Document]\nExtension=.doc\n[Registry.Override]\nKey=Software\\Classes\\.doc\\OpenWithProgids\nName=Demo.Document")]
    public void RejectsInvalidHandlers(string extra)
    {
        Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(PROJECT + "\n" + extra, ".", scanFiles: false));
    }

    /// <summary>Full validation requires the handler and the selected icon to exist in the package.</summary>
    [Fact]
    public void ResolvesHandlerAndIconFromPayload()
    {
        var root = Directory.CreateTempSubdirectory("NanoProtocol-");
        try
        {
            var payload = root.CreateSubdirectory("app");
            File.WriteAllText(Path.Combine(payload.FullName, "Demo.exe"), "demo");
            File.WriteAllText(Path.Combine(payload.FullName, "Open.exe"), "open");
            File.WriteAllText(Path.Combine(payload.FullName, "Icon.ico"), "icon");
            var source = PROJECT + "\nName=Demo Links\nTarget=Open.exe\nIcon=Icon.ico\nIconIndex=0";
            var input = ProjectCompiler.CompileText(source, root.FullName);
            Assert.Equal("demo+test.1", Assert.Single(input.Plan.UrlProtocols).Get("Scheme"));
            foreach (var missing in new[] { "Open.exe", "Icon.ico" })
            {
                Assert.Throws<ScriptException>(() => ProjectCompiler.CompileText(source.Replace(missing, "Missing" + missing), root.FullName));
            }
        }
        finally
        {
            root.Delete(true);
        }
    }
}
