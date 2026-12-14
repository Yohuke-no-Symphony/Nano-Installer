using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NanoInstaller.Core;
using NanoInstaller.Wizard;

namespace NanoInstaller.Studio;

/// <summary>Edits the same tagged control hierarchy that is displayed by the installation wizard.</summary>
public sealed partial class DesignSurface : UserControl, IDisposable
{
    private readonly Grid host;
    private readonly Grid frame;
    private readonly Border guide;
    private readonly DesignerOverlay overlay;
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private WizardView? view;
    private StudioViewModel? model;
    private StudioGesture? gesture;
    private DesignerPlacement? placement;

    /// <summary>Connects pointer gestures to the visual document.</summary>
    public DesignSurface()
    {
        AvaloniaXamlLoader.Load(this);
        host = this.FindControl<Grid>("PageHost")!;
        frame = this.FindControl<Grid>("PageFrame")!;
        guide = this.FindControl<Border>("DropGuide")!;
        overlay = this.FindControl<DesignerOverlay>("SelectionLayer")!;
        DataContextChanged += OnModelChanged;
        refreshTimer.Tick += RenderPreview;
        host.LayoutUpdated += RefreshSelection;
        host.AddHandler(PointerPressedEvent, OnStart, RoutingStrategies.Tunnel);
        host.AddHandler(KeyDownEvent, (_, e) => model?.Designer.HandleKey(e), RoutingStrategies.Tunnel);
    }

    private void OnModelChanged(object? sender, EventArgs e)
    {
        Disconnect();
        model = DataContext as StudioViewModel;
        if (model is not null)
        {
            model.DesignChanged += SchedulePreview;
            model.PropertyChanged += ModelChanged;
            SchedulePreview();
        }
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StudioViewModel.Selected) or nameof(StudioViewModel.Zoom) or nameof(StudioViewModel.Section))
        {
            RefreshSelection(this, EventArgs.Empty);
        }
    }

    private void RefreshSelection(object? sender, EventArgs e)
    {
        if (model is { IsDesigner: true } && placement?.Selected is { } current)
        {
            overlay.Select(placement.BoundsOf(current), model.Designer.CanMove(model.Section), model.Zoom);
        }
        else
        {
            overlay.Select(null, false, model?.Zoom ?? 1);
        }
    }

    private void SchedulePreview()
    {
        refreshTimer.Stop();
        refreshTimer.Start();
    }

    private void RenderPreview(object? sender, EventArgs e)
    {
        refreshTimer.Stop();
        if (model is not { IsDesigner: true })
        {
            return;
        }
        if (model.CreatePreview(design: true) is not { } request)
        {
            gesture?.Cancel();
            placement = null;
            overlay.Select(null, false, model.Zoom);
            return;
        }
        try
        {
            var next = new WizardView(request, model.PageId, LayoutVocabulary.States[model.DesignState]);
            gesture?.Cancel();
            placement = null;
            host.Children.Clear();
            view?.Dispose();
            view = next;
            frame.Width = Dimension("Width", 848);
            frame.Height = Dimension("Height", 568);
            host.Children.Add(new ThemeVariantScope
            {
                RequestedThemeVariant = request.Plan.Theme.GetValueOrDefault("Mode") == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light,
                Child = next
            });
            placement = new(host, overlay, next, model);
            host.UpdateLayout();
            RefreshSelection(this, EventArgs.Empty);

            double Dimension(string key, int fallback)
            {
                var value = int.TryParse(request.Plan.Window.GetValueOrDefault(key), out var number) ? number : fallback;
                return int.TryParse(request.Plan.Window.GetValueOrDefault("Min" + key), out var min) ? Math.Max(min, value) : value;
            }
        }
        catch (Exception error)
        {
            model.Report(error);
        }
    }

    internal bool ContainsPreview(Visual hit) => hit == host || host.IsVisualAncestorOf(hit);

    internal void Highlight(bool active)
    {
        guide.IsVisible = active;
        if (!active)
        {
            overlay.Preview(null);
        }
    }

    internal DesignerTarget? ShowPlacement(Window root, Point location, string type)
    {
        if (model is not { IsDesigner: true, CanEdit: true } || root.TranslatePoint(location, host) is not { } point)
        {
            return null;
        }
        var container = LayoutVocabulary.Containers.Contains(type);
        var size = new Size(container || type == "DirectoryPicker" ? 360 : 180,
            container || type is "ComponentList" or "Summary" or "LicenseViewer" or "StepList" ? 120 : 38);
        return placement?.Resolve(point, size);
    }

    internal void Place(Window root, Point location, string type)
    {
        if (refreshTimer.IsEnabled)
        {
            RenderPreview(null, EventArgs.Empty);
            root.UpdateLayout();
        }
        if (ShowPlacement(root, location, type) is { } target)
        {
            overlay.Preview(null);
            model?.AddControl(type, target);
            host.Focus();
        }
    }

    private void OnStart(object? sender, PointerPressedEventArgs e)
    {
        if (model is not { CanEdit: true, IsDesigner: true } document || placement == null ||
            TopLevel.GetTopLevel(host) is not Window root || e.Source is Visual hit && hit.GetSelfAndVisualAncestors().OfType<ScrollBar>().Any())
        {
            return;
        }
        var pressed = e.GetCurrentPoint(host);
        if (!pressed.Properties.IsLeftButtonPressed && !pressed.Properties.IsRightButtonPressed)
        {
            return;
        }
        gesture?.Cancel();
        if (refreshTimer.IsEnabled)
        {
            RenderPreview(null, EventArgs.Empty);
            if (placement == null)
            {
                return;
            }
        }
        host.Focus();
        var handle = overlay.HitHandle(pressed.Position);
        var control = handle == default ? placement.FindItem(pressed.Position) : placement.Selected;
        if (control?.Tag is not string id || placement.BoundsOf(control) is not { } bounds)
        {
            document.Select("Pages." + document.PageId);
            e.Handled = true;
            return;
        }
        var section = "Controls." + id;
        document.Select(section);
        if (pressed.Properties.IsRightButtonPressed)
        {
            return;
        }
        e.Handled = true;
        if (!document.Designer.CanMove(section))
        {
            return;
        }
        var opacity = control.Opacity;
        var offset = (Vector)(pressed.Position - bounds.Position);
        var position = DesignerTarget.Current(document.Script!, section);
        gesture = new(host, document, root, e.Pointer, e.GetPosition(root))
        {
            Moved = point =>
            {
                if (root.TranslatePoint(point, host) is { } current)
                {
                    control.Opacity = .55;
                    if (handle == default)
                    {
                        placement?.Resolve(current, bounds.Size, control, offset);
                    }
                    else
                    {
                        overlay.Preview(ResizeBounds(current));
                    }
                }
            },
            Released = (point, dragged) =>
            {
                if (!dragged || root.TranslatePoint(point, host) is not { } current)
                {
                    return;
                }
                if (handle != default)
                {
                    var resized = ResizeBounds(current);
                    document.Designer.Resize(section, position.X + (int)Math.Round(resized.X - bounds.X),
                        position.Y + (int)Math.Round(resized.Y - bounds.Y), (int)Math.Round(resized.Width), (int)Math.Round(resized.Height));
                }
                else if (root.InputHitTest(point) is Visual target && ContainsPreview(target) &&
                    placement?.Resolve(current, bounds.Size, control, offset) is { } destination)
                {
                    overlay.Preview(null);
                    document.Designer.Move(section, destination);
                }
            },
            Reset = () =>
            {
                control.Opacity = opacity;
                overlay.Preview(null);
                gesture = null;
            }
        };
        gesture.Capture();

        Rect ResizeBounds(Point current)
        {
            var delta = current - pressed.Position;
            var width = Constrain(bounds.Width + handle.X * delta.X, control.MinWidth, control.MaxWidth);
            var height = Constrain(bounds.Height + handle.Y * delta.Y, control.MinHeight, control.MaxHeight);
            return new(handle.X < 0 ? bounds.Right - width : bounds.X, handle.Y < 0 ? bounds.Bottom - height : bounds.Y, width, height);
        }
    }

    private static double Constrain(double value, double minimum, double maximum)
    {
        const double MAX_SIZE = 65534;
        minimum = Math.Clamp(minimum, 1, MAX_SIZE);
        return Math.Clamp(value, minimum, Math.Clamp(maximum, minimum, MAX_SIZE));
    }

    private void Disconnect()
    {
        gesture?.Cancel();
        refreshTimer.Stop();
        if (model is not null)
        {
            model.DesignChanged -= SchedulePreview;
            model.PropertyChanged -= ModelChanged;
            model = null;
        }
        placement = null;
        host.Children.Clear();
        view?.Dispose();
        view = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Disconnect();
        host.LayoutUpdated -= RefreshSelection;
        refreshTimer.Tick -= RenderPreview;
        DataContextChanged -= OnModelChanged;
    }
}
