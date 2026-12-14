using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NanoInstaller.Studio;

internal sealed class StudioGesture(Control owner, StudioViewModel model, Window root, IPointer pointer, Point start)
{
    internal Action<Point, KeyModifiers>? Moved { get; init; }
    internal Action<Point, bool, KeyModifiers>? Released { get; init; }
    internal Action? Reset { get; init; }
    private Point lastPoint;
    private bool leftAlt;
    private bool rightAlt;
    private bool dragging;
    private bool active;

    internal void Capture()
    {
        active = true;
        owner.PointerCaptureLost += OnLost;
        owner.DetachedFromVisualTree += OnDetached;
        owner.DataContextChanged += OnCancelled;
        root.Deactivated += OnCancelled;
        root.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, true);
        root.AddHandler(InputElement.KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel, true);
        root.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, true);
        root.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, true);
        model.PropertyChanged += OnDocumentChange;
        pointer.Capture(owner);
    }

    private void OnDocumentChange(object? sender, PropertyChangedEventArgs e)
    {
        if (!model.CanEdit || e.PropertyName is nameof(StudioViewModel.Source) or nameof(StudioViewModel.Zoom) ||
            e.PropertyName == nameof(StudioViewModel.Mode) && !model.IsDesigner)
        {
            Cancel();
        }
    }

    private void OnLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (e.Pointer == pointer)
        {
            Cancel();
        }
    }

    private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => Cancel();

    private void OnCancelled(object? sender, EventArgs e) => Cancel();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
            return;
        }
        UpdateModifier(e, true);
    }

    private void OnKeyUp(object? sender, KeyEventArgs e) => UpdateModifier(e, false);

    private void UpdateModifier(KeyEventArgs e, bool pressed)
    {
        if (e.Key == Key.LeftAlt || e.PhysicalKey == PhysicalKey.AltLeft)
        {
            leftAlt = pressed;
        }
        else if (e.Key == Key.RightAlt || e.PhysicalKey == PhysicalKey.AltRight)
        {
            rightAlt = pressed;
        }
        else
        {
            return;
        }
        e.Handled = true;
        if (dragging)
        {
            Moved?.Invoke(lastPoint, Modifiers(e.KeyModifiers & ~KeyModifiers.Alt));
        }
    }

    private KeyModifiers Modifiers(KeyModifiers modifiers) => leftAlt || rightAlt ? modifiers | KeyModifiers.Alt : modifiers;

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != pointer)
        {
            return;
        }
        e.Handled = true;
        if (!e.GetCurrentPoint(root).Properties.IsLeftButtonPressed)
        {
            Cancel();
            return;
        }
        lastPoint = e.GetPosition(root);
        dragging |= ((Vector)(lastPoint - start)).Length >= 6;
        if (dragging)
        {
            Moved?.Invoke(lastPoint, Modifiers(e.KeyModifiers));
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != pointer || e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }
        e.Handled = true;
        var point = e.GetPosition(root);
        dragging |= ((Vector)(point - start)).Length >= 6;
        Cancel();
        Released?.Invoke(point, dragging, Modifiers(e.KeyModifiers));
    }

    internal void Cancel()
    {
        if (!active)
        {
            return;
        }
        active = false;
        owner.PointerCaptureLost -= OnLost;
        owner.DetachedFromVisualTree -= OnDetached;
        owner.DataContextChanged -= OnCancelled;
        root.Deactivated -= OnCancelled;
        root.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        root.RemoveHandler(InputElement.KeyUpEvent, OnKeyUp);
        root.RemoveHandler(InputElement.PointerMovedEvent, OnMoved);
        root.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
        model.PropertyChanged -= OnDocumentChange;
        if (pointer.Captured == owner)
        {
            pointer.Capture(null);
        }
        Reset?.Invoke();
    }
}
