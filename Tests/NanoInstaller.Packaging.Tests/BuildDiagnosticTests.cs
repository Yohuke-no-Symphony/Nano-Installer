using NanoInstaller.Core;

namespace NanoInstaller.Packaging.Tests;

/// <summary>Verifies that structured progress and failures preserve the legacy package builder contract.</summary>
public sealed class BuildDiagnosticTests
{
    /// <summary>Missing templates report a localizable path and the same exception for both entry points.</summary>
    [Fact]
    public async Task MissingTemplateRetainsEnglishPathAndProgress()
    {
        var missing = Path.Combine(AppContext.BaseDirectory, "missing-" + Guid.NewGuid().ToString("N"));
        var input = new BuildInput(new() { Output = { ["FileName"] = "Example.exe" } }, []);
        var original = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var progress = new TaskCompletionSource<DiagnosticMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldError = Assert.Throws<FileNotFoundException>(() =>
            PackageBuilder.Build(input, missing, missing, new Progress<string>(original.SetResult)));
        var error = Assert.Throws<FileNotFoundException>(() =>
            PackageBuilder.BuildWithDiagnostics(input, missing, missing, new Progress<DiagnosticMessage>(progress.SetResult)));
        var current = await progress.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Build.CheckTemplate", current.Key);
        Assert.Equal("Checking Windows template", current.English);
        Assert.Equal(await original.Task.WaitAsync(TimeSpan.FromSeconds(5)), current.English);
        var message = Assert.IsType<DiagnosticMessage>(DiagnosticMessage.From(error));
        Assert.Equal("Diagnostic.MissingTemplate", message.Key);
        Assert.Equal(Path.Combine(missing, "template.json"), Assert.Single(message.Arguments));
        Assert.Equal(oldError.Message, message.English);
        Assert.Equal(error.Message, oldError.Message);
        Assert.False(Directory.Exists(missing));
    }
}
