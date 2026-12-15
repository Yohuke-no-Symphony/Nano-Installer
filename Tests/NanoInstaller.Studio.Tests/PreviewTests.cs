using Avalonia.Headless.XUnit;
using NanoInstaller.Wizard;
using Xunit;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks the virtual installation inventory without touching the actual operating system.</summary>
public sealed class PreviewTests
{
    /// <summary>The selected scope, components and conditions govern the same inventory as setup.</summary>
    [AvaloniaFact]
    public async Task SimulatedChoicesAffectFilesRegistryAndShortcuts()
    {
        using var studio = new StudioViewModel();
        studio.Source += """

            [Components.Extras]
            Name=Extras
            Selected=false

            [Files.Extras]
            Source=nonexistent
            Target=plugins
            Required=addon.dll
            Component=Extras

            [Directories.Data]
            Path=data/cache
            Condition=Task.DesktopShortcut

            [Registry.Workspace]
            Key=Software\Vendor\MyApp
            Name=Root
            Value={app}
            Condition=Scope == 'AllUsers'

            [FileAssociations.Project]
            Extension=.myproject
            Component=Extras

            [Prerequisites.Framework]
            Source=nonexistent/runtime.msi
            Name=Example runtime
            RequireAdmin=true

            [Environment.Home]
            Type=SetVariable
            Name=APP_HOME
            Value={app}\{scope}
            Component=Extras

            [UrlProtocols.Launch]
            Scheme=demo-project
            Component=Extras

            [Environment.Path]
            Type=AddToPath
            Target=plugins
            Component=Extras
            """;
        var request = studio.CreatePreview();
        Assert.True(request is not null, studio.Diagnostic);
        using var wizard = new WizardViewModel(request, (_, _, _) => throw new InvalidOperationException());
        await wizard.NextAsync();
        wizard.AllUsers = true;
        wizard.DesktopShortcut = true;
        wizard.Components.Single().Selected = true;
        await wizard.NextAsync();
        await wizard.NextAsync();
        Assert.True(wizard.Success, wizard.Error);
        Assert.Contains(studio.Output, line => line.Detail.Contains(@"plugins\addon.dll"));
        Assert.Contains(studio.Output, line => line.Detail.Contains(@"data\cache"));
        Assert.Contains(studio.Output, line => line.Detail.Contains(@"HKLM\Software\Vendor\MyApp") && line.Detail.Contains(wizard.Directory));
        Assert.Contains(studio.Output, line => line.Detail.Contains("Desktop") && line.Detail.Contains("My App.lnk"));
        Assert.Contains(studio.Output, line => line.Detail.Contains("Environment") && line.Detail.Contains("plugins"));
        Assert.Contains(studio.Output, line => line.Detail.Contains(@"HKLM\Software\Classes\.myproject\OpenWithProgids"));
        Assert.Contains(studio.Output, line => line.Detail.Contains(@"\Environment\APP_HOME = " + wizard.Directory + @"\AllUsers"));
        Assert.Contains(studio.Output, line => line.Detail.Contains(@"HKLM\Software\Classes\demo-project\URL Protocol"));
        Assert.Contains(studio.Output, line => line.Detail.Contains("Example runtime"));
        Assert.Equal(1, studio.BottomTab);
        await request.Simulate!(request.Defaults, CancellationToken.None);
        Assert.DoesNotContain(studio.Output, line => line.Detail.Contains("addon.dll") || line.Detail.Contains("cache") ||
            line.Detail.Contains("Desktop") || line.Detail.Contains("HKLM") || line.Detail.Contains(".myproject") ||
            line.Detail.Contains("APP_HOME") || line.Detail.Contains("demo-project"));
    }

    /// <summary>A scanned manifest is reused without reopening any input files and invalidated on edit.</summary>
    [Fact]
    public async Task CachedScanBelongsOnlyToCurrentRevision()
    {
        using var studio = new StudioViewModel();
        var directory = Directory.CreateTempSubdirectory("NanoPreview-");
        try
        {
            await studio.WriteAsync(Path.Combine(directory.FullName, "project.nsiw"));
            var payload = directory.CreateSubdirectory("payload");
            await File.WriteAllTextAsync(Path.Combine(payload.FullName, "MyApp.exe"), "sample", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(payload.FullName, "data.bin"), "sample", TestContext.Current.CancellationToken);
            await studio.ValidateCommand.ExecuteAsync(null);
            Assert.Equal(2, studio.Files.Length);
            payload.Delete(true);
            var scanned = studio.CreatePreview()!;
            Assert.Equal(12, scanned.RequiredBytes);
            await scanned.Simulate!(scanned.Defaults, TestContext.Current.CancellationToken);
            Assert.Contains(studio.Output, line => line.Detail.Contains("data.bin"));
            studio.Source += "\n; new revision";
            var edited = studio.CreatePreview()!;
            Assert.Equal(0, edited.RequiredBytes);
            await edited.Simulate!(edited.Defaults, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(studio.Output, line => line.Detail.Contains("data.bin"));
            Assert.Contains(studio.Output, line => line.Detail.Contains("MyApp.exe"));
            Assert.Single(directory.GetFiles());
            Assert.Empty(directory.GetDirectories());
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
