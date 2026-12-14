using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(NanoInstaller.Studio.Tests.TestAppBuilder))]
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace NanoInstaller.Studio.Tests;

/// <summary>Hosts installer controls without using an interactive desktop.</summary>
public static class TestAppBuilder
{
    /// <summary>Initializes the standard theme in a headless application.</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UseSkia().UseHeadless(new() { UseHeadlessDrawing = false });
    }
}
