using NanoInstaller.Compiler;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises the shared project templates without invoking the packaging toolchain.</summary>
public sealed class QuickStartTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("Nano quick start ");
    private string Library => Path.Combine(root.FullName, "templates");

    /// <summary>Runtime symbols in a saved layout cannot replace build settings in the new project.</summary>
    [Fact]
    public async Task TemplateKeepsRuntimeNamesThatOverlapBuildVariables()
    {
        var source = ScriptDocument.Parse(await File.ReadAllTextAsync(ProjectTemplates.Resolve("Modern"),
            TestContext.Current.CancellationToken));
        source.Set("Setup", "Version", "2.0.0");
        source.Set("Setup", "FileVersion", "2.0.0.0");
        source.Set("Setup", "Tag", "v2.0.0");
        source.Set("Output", "FileName", "original.exe");
        source.Set("Files.Application", "Source", "original");
        source.Remove("Variables", "Payload");
        string[] names = ["payload", "BuildPayload", "BuildPayload2", "ProductVersion", "FileVersion", "Tag"];
        foreach (var name in names)
        {
            source.Set("Variables", name, "runtime:string:ui-" + name);
        }
        source.Set("Computed", "Caption", "join(' ', " + string.Join(", ", names) + ")");
        source.Set("Controls.ProductName", "Binding", "Computed.Caption");
        var saved = new LayoutTemplateStore(Library).Save("Custom", source.ToString(), root.FullName);
        var template = new StudioTemplate("Custom", saved, "en-US", Personal: true);
        var path = await new NewProjectRequest("Other", "NewId", "Other.exe", root.FullName, "NewPayload",
            Template: template).CreateAsync();
        var plan = ProjectCompiler.Compile(path, scanFiles: false).Plan;
        foreach (var name in names)
        {
            Assert.Equal("ui-" + name, plan.Variables[name]);
        }
        Assert.Equal("1.0.0", plan.Get("Version"));
        Assert.Equal("1.0.0.0", plan.Get("FileVersion"));
        Assert.Equal("v1.0.0", plan.Get("Tag"));
        Assert.Equal("NewId-1.0.0-win-x64-setup.exe", plan.Output["FileName"]);
        Assert.Equal("NewPayload", Assert.Single(plan.Files).Get("Source"));
    }

    /// <summary>Every shipped layout can start a project, including a deliberately incomplete canvas.</summary>
    [Fact]
    public async Task BuiltInTemplatesProduceIndependentProjects()
    {
        var model = new NewProjectViewModel(new("zh-CN"), root.FullName, Library);
        Assert.Equal(7, model.Templates.Count);
        foreach (var template in model.Templates)
        {
            var id = Path.GetFileNameWithoutExtension(template.Path);
            var path = await new NewProjectRequest("Product " + id, id, id + ".exe", root.FullName, Template: template).CreateAsync();
            var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            var draft = ProjectCompiler.CompileDesign(text, root.FullName);
            Assert.Equal(2, draft.Plan.SchemaVersion);
            Assert.DoesNotContain("My App", text);
            if (id == "Blank")
            {
                Assert.Throws<ScriptException>(() => ProjectCompiler.Compile(path, scanFiles: false));
                continue;
            }
            Assert.Equal(id, ProjectCompiler.Compile(path, scanFiles: false).Plan.Get("Id"));
        }
        Assert.Throws<ArgumentException>(() => ProjectTemplates.Resolve("../Legacy"));
    }

    /// <summary>A blank design can grow a shared sidebar next to the page canvas from the visual tools alone.</summary>
    [Fact]
    public async Task BlankCanvasAllowsSharedAndLocalInsertions()
    {
        using var model = new StudioViewModel();
        await model.LoadAsync(ProjectTemplates.Resolve("Blank"));
        model.Select("Controls.Shell");
        model.AddControlCommand.Execute("StackPanel");
        var panel = model.Section;
        Assert.Equal("Shared", model.Script!.Get(panel, "Scope"));
        Assert.Equal("Shell", model.Script.Get(panel, "Parent"));
        model.Select("Controls.Canvas");
        model.AddControlCommand.Execute("Text");
        Assert.Equal("Welcome", model.Script.Get(model.Section, "Page"));
        Assert.Equal("Canvas", model.Script.Get(model.Section, "Parent"));
        ProjectCompiler.CompileDesign(model.Source, root.FullName);
    }

    /// <summary>Reusing a saved design brings along its images without importing any build credentials or payload.</summary>
    [Fact]
    public async Task LayoutLibraryIsPortableAndSeparateFromTheOriginalProduct()
    {
        var token = TestContext.Current.CancellationToken;
        var script = ScriptDocument.Parse(await File.ReadAllTextAsync(ProjectTemplates.Resolve("Quick"), token));
        script.Set("Setup", "Name", "Old Company");
        script.Set("Variables", "Payload", "build:path:old/private");
        script.Set("Variables", "Unused", "runtime:path:private-directory");
        script.Set("Variables", "ShowTitle", "runtime:bool:true");
        script.Set("Controls.ProductName", "Condition", "ShowTitle");
        script.Set("Theme", "logo", "pic.png");
        script.Set("Signing", "KeyEnvironment", "PRIVATE_KEY_NAME");
        await File.WriteAllBytesAsync(Path.Combine(root.FullName, "pic.png"), [1, 2, 3], token);
        var library = new LayoutTemplateStore(Library);
        var saved = library.Save("My Style", script.ToString(), root.FullName);
        var text = await File.ReadAllTextAsync(saved, token);
        Assert.Contains("ShowTitle=runtime:bool:true", text);
        Assert.DoesNotContain("private-directory", text);
        Assert.DoesNotContain("Old Company", text);
        Assert.DoesNotContain("old/private", text);
        Assert.DoesNotContain("PRIVATE_KEY_NAME", text);
        Assert.Throws<IOException>(() => library.Save("My Style", script.ToString(), root.FullName));
        Assert.Throws<InvalidDataException>(() => library.Save("../escape", script.ToString(), root.FullName));
        var template = new NewProjectViewModel(new("en-US"), root.FullName, Library).Templates.Single(x => x.Name == "My Style");
        var target = await new NewProjectRequest("Other", "NewId", "Other.exe", root.FullName, Template: template).CreateAsync();
        Directory.Delete(Library, true);
        var copy = ProjectCompiler.Compile(target, scanFiles: false).Plan;
        Assert.Equal("NewId", copy.Get("Id"));
        Assert.Equal("NewId.assets/0000.png", copy.Theme["Logo"]);
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(Path.Combine(root.FullName, copy.Theme["Logo"]), token));
    }

    /// <summary>Both license sources must travel with the template and its derived project.</summary>
    [Fact]
    public async Task ReusedTemplateRetainsLocalizedAgreements()
    {
        var token = TestContext.Current.CancellationToken;
        var quick = ScriptDocument.Parse(await File.ReadAllTextAsync(ProjectTemplates.Resolve("Quick"), token));
        quick.Set("Layout", "StartPage", "Terms");
        var source = quick.ToString() + """

            [Pages.Terms]
            Type=License
            Order=5
            LicenseFile=LICENSE
            LicenseFile.zh-CN=local.txt

            [Controls.Agreement]
            Type=LicenseViewer
            Page=Terms

            [Controls.Proceed]
            Type=Button
            Scope=Shared
            Parent=Footer
            OnPage=Terms
            Action=Next
            """;
        var original = root.CreateSubdirectory("original");
        await File.WriteAllTextAsync(Path.Combine(original.FullName, "LICENSE"), LicenseFixture.TEXT, token);
        await File.WriteAllTextAsync(Path.Combine(original.FullName, "local.txt"), "许可原文", token);
        var saved = new LayoutTemplateStore(Library).Save("Terms", source, original.FullName);
        original.Delete(true);
        var template = new StudioTemplate("Terms", saved, "en-US", Personal: true);
        var project = await new NewProjectRequest("Other", "NewId", "Other.exe", root.FullName, Template: template).CreateAsync();
        Directory.Delete(Library, true);
        var terms = ProjectCompiler.Compile(project, scanFiles: false).Plan.Pages.Single(page => page.Id == "Terms");
        Assert.Equal(LicenseFixture.TEXT, await File.ReadAllTextAsync(Path.Combine(root.FullName, terms.Get("LicenseFile")), token));
        Assert.Equal("许可原文", await File.ReadAllTextAsync(Path.Combine(root.FullName, terms.Get("LicenseFile.zh-CN")), token));
    }

    /// <summary>Opening a legacy document never rewrites it, and conversion is a single undo step.</summary>
    [Fact]
    public void UpgradeIsOptInAndUndoable()
    {
        using var model = new StudioViewModel();
        var original = model.Source;
        Assert.False(model.UsesLayout);
        model.ConvertLayoutCommand.Execute(null);
        Assert.True(model.UsesLayout);
        Assert.True(model.IsDesigner);
        model.UndoCommand.Execute(null);
        Assert.Equal(original, model.Source);
        Assert.False(model.UsesLayout);
    }

    /// <summary>Removes the isolated library and generated source files.</summary>
    public void Dispose() => root.Delete(true);
}
