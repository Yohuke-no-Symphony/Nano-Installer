using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NanoInstaller.Studio;

[SupportedOSPlatform("macos")]
internal static partial class StudioMacCaption
{
    private const string OBJC = "/usr/lib/libobjc.A.dylib";
    private const double FALLBACK_WIDTH = 84;

    internal static double RightEdge(nint window)
    {
        var content = Object(window, Selector("contentView"));
        if (content == 0)
        {
            return FALLBACK_WIDTH;
        }

        var buttonSelector = Selector("standardWindowButton:");
        var hiddenSelector = Selector("isHiddenOrHasHiddenAncestor");
        var windowSelector = Selector("window");
        var origin = Bounds(content).X;
        var right = 0d;
        for (var index = 0; index < 3; index++)
        {
            var button = StandardButton(window, buttonSelector, index);
            if (button == 0 || IsHidden(button, hiddenSelector) != 0 || Object(button, windowSelector) != window)
            {
                continue;
            }

            var rect = InContent(button, content);
            var edge = rect.X + rect.Width - origin;
            if (rect.Width > 0 && double.IsFinite(edge))
            {
                right = Math.Max(right, edge);
            }
        }

        return right > 0 ? Math.Ceiling(right) : FALLBACK_WIDTH;
    }

    private static StudioMacRect Bounds(nint view)
    {
        var selector = Selector("bounds");
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            BoundsIntel(out var rect, view, selector);
            return rect;
        }
        return BoundsArm(view, selector);
    }

    private static StudioMacRect InContent(nint button, nint content)
    {
        var selector = Selector("convertRect:toView:");
        var local = Bounds(button);
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            ConvertIntel(out var rect, button, selector, local, content);
            return rect;
        }
        return ConvertArm(button, selector, local, content);
    }

    [LibraryImport(OBJC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend")]
    private static partial nint Object(nint receiver, nint selector);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend")]
    private static partial byte IsHidden(nint receiver, nint selector);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend")]
    private static partial nint StandardButton(nint receiver, nint selector, nint index);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend")]
    private static partial StudioMacRect BoundsArm(nint receiver, nint selector);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend_stret")]
    private static partial void BoundsIntel(out StudioMacRect rect, nint receiver, nint selector);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend")]
    private static partial StudioMacRect ConvertArm(nint receiver, nint selector, StudioMacRect bounds, nint content);

    [LibraryImport(OBJC, EntryPoint = "objc_msgSend_stret")]
    private static partial void ConvertIntel(out StudioMacRect rect, nint receiver, nint selector, StudioMacRect bounds, nint content);
}
