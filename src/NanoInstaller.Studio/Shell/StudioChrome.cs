using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace NanoInstaller.Studio;

internal sealed class StudioChrome : IDisposable
{
    private const double BUTTON_GAP = 6;
    private const double WINDOWS_BUTTON_WIDTH = 46;
    private readonly Window window;
    private readonly Control bar;
    private readonly Thickness initialMargin;
    private bool pending;
    private bool disposed;

    internal StudioChrome(Window window, Control bar)
    {
        this.window = window;
        this.bar = bar;
        initialMargin = bar.Margin;
        window.Opened += Schedule;
        window.ScalingChanged += Schedule;
        window.PropertyChanged += WindowChanged;
        if (window.IsVisible)
        {
            Schedule(this, EventArgs.Empty);
        }
    }

    /// <summary>Stops watching the window and cancels any deferred measurement.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        window.Opened -= Schedule;
        window.ScalingChanged -= Schedule;
        window.PropertyChanged -= WindowChanged;
    }

    internal static double LogicalCaptionWidth(double pixels, double scaling, bool canMinimize, bool canMaximize)
    {
        if (pixels > 0 && double.IsFinite(pixels) && scaling > 0 && double.IsFinite(scaling))
        {
            return Math.Ceiling(pixels / scaling);
        }

        return WINDOWS_BUTTON_WIDTH * (1 + (canMinimize ? 1 : 0) + (canMaximize ? 1 : 0));
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TopLevel.ClientSizeProperty || args.Property == Window.WindowDecorationMarginProperty ||
            args.Property == Window.WindowStateProperty || args.Property == Window.CanMinimizeProperty ||
            args.Property == Window.CanMaximizeProperty)
        {
            Schedule(sender, args);
        }
    }

    private void Schedule(object? sender, EventArgs args)
    {
        if (!pending && !disposed)
        {
            pending = true;
            Dispatcher.UIThread.Post(UpdateMargin, DispatcherPriority.Loaded);
        }
    }

    private void UpdateMargin()
    {
        pending = false;
        if (disposed || !window.IsVisible || window.WindowState == WindowState.Minimized)
        {
            return;
        }

        var left = initialMargin.Left;
        var right = initialMargin.Right;
        if (window.WindowState != WindowState.FullScreen && window.TryGetPlatformHandle() is { Handle: not 0 } handle)
        {
            if (OperatingSystem.IsMacOS() && handle.HandleDescriptor == "NSWindow")
            {
                left += StudioMacCaption.RightEdge(handle.Handle) + BUTTON_GAP;
            }
            else if (OperatingSystem.IsWindows() && handle.HandleDescriptor == "HWND")
            {
                right += LogicalCaptionWidth(StudioWindowsCaption.Width(handle.Handle),
                    window.RenderScaling, window.CanMinimize, window.CanMaximize) + BUTTON_GAP;
            }
        }

        var margin = new Thickness(left, initialMargin.Top, right, initialMargin.Bottom);
        if (bar.Margin != margin)
        {
            bar.SetCurrentValue(Layoutable.MarginProperty, margin);
        }
    }
}
