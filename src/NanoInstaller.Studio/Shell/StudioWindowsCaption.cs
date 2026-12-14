using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NanoInstaller.Studio;

[SupportedOSPlatform("windows")]
internal static partial class StudioWindowsCaption
{
    private const uint DWMWA_CAPTION_BUTTON_BOUNDS = 5;

    internal static double Width(nint window)
    {
        var result = DwmGetWindowAttribute(window, DWMWA_CAPTION_BUTTON_BOUNDS, out var rect,
            (uint)Marshal.SizeOf<StudioWindowsRect>());
        return result == 0 && rect.Bottom > rect.Top ? (double)rect.Right - rect.Left : 0;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out StudioWindowsRect bounds, uint size);
}
