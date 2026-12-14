using Avalonia;

namespace NanoInstaller.Studio;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
