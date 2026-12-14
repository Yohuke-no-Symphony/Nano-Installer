using System.Runtime.Versioning;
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
    private readonly StudioTitleBar bar;
    private readonly Thickness initialMargin;
    private double minimumHeight;
    private double appliedHeight;
    private bool pending;
    private bool disposed;

    internal StudioChrome(Window window, StudioTitleBar bar)
    {
        this.window = window;
        this.bar = bar;
        initialMargin = bar.Margin;
        minimumHeight = bar.Height;
        appliedHeight = minimumHeight;
        window.Opened += Schedule;
        window.ScalingChanged += Schedule;
        window.PropertyChanged += WindowChanged;
        bar.PropertyChanged += TitleBarChanged;
        RefreshLayout();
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
        bar.PropertyChanged -= TitleBarChanged;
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
            args.Property == Window.CanMaximizeProperty || args.Property == Visual.IsVisibleProperty)
        {
            Schedule(sender, args);
        }
    }

    private void TitleBarChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Layoutable.HeightProperty && !bar.Height.Equals(appliedHeight))
        {
            minimumHeight = bar.Height;
            Schedule(sender, args);
        }
    }

    private void Schedule(object? sender, EventArgs args)
    {
        if (!pending && !disposed)
        {
            pending = true;
            Dispatcher.UIThread.Post(RefreshLayout, DispatcherPriority.Loaded);
        }
    }

    private void RefreshLayout()
    {
        pending = false;
        if (disposed || window.WindowState == WindowState.Minimized ||
            window.TryGetPlatformHandle() is not { Handle: not 0 } handle)
        {
            return;
        }

        if (OperatingSystem.IsMacOS() && handle.HandleDescriptor == "NSWindow")
        {
            RefreshMacLayout(handle.Handle);
        }
        else if (OperatingSystem.IsWindows() && handle.HandleDescriptor == "HWND" && window.IsVisible)
        {
            var right = initialMargin.Right;
            if (window.WindowState != WindowState.FullScreen)
            {
                right += LogicalCaptionWidth(StudioWindowsCaption.Width(handle.Handle),
                    window.RenderScaling, window.CanMinimize, window.CanMaximize) + BUTTON_GAP;
            }

            var margin = new Thickness(initialMargin.Left, initialMargin.Top, right, initialMargin.Bottom);
            if (bar.Margin != margin)
            {
                bar.SetCurrentValue(Layoutable.MarginProperty, margin);
            }
        }
    }

    [SupportedOSPlatform("macos")]
    private void RefreshMacLayout(nint handle)
    {
        if (StudioMacCaption.IsFullScreen(handle))
        {
            StudioMacCaption.RemoveToolbar(handle);
            bar.Padding = default;
            appliedHeight = minimumHeight;
            bar.SetCurrentValue(Layoutable.HeightProperty, appliedHeight);
            return;
        }

        if (window.WindowState == WindowState.FullScreen)
        {
            return;
        }

        StudioMacCaption.EnsureToolbar(handle);
        var bounds = StudioMacCaption.MeasureBounds(handle);
        var centeredHeight = bounds.Center.Y * 2;
        if (!double.IsFinite(centeredHeight) || centeredHeight <= 0)
        {
            return;
        }

        appliedHeight = Math.Max(double.IsFinite(minimumHeight) ? minimumHeight : 0, Math.Ceiling(centeredHeight));
        bar.Padding = new(Math.Max(0, bounds.Right), 0, 0, appliedHeight - centeredHeight);
        bar.SetCurrentValue(Layoutable.HeightProperty, appliedHeight);
    }
}
