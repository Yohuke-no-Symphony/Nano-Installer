using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace NanoInstaller.Studio;

/// <summary>Edits the shared source and navigates to compiler diagnostics.</summary>
public sealed partial class SourceEditor : UserControl
{
    private readonly TextBox input;
    private readonly TextBlock position;
    private readonly Popup popup;
    private readonly ListBox suggestions;
    private TextPresenter? presenter;
    private SourceLineNumbers? lineNumbers;
    private SourceCompletionResult? completion;

    /// <summary>Connects statement completion to the native Avalonia input control.</summary>
    public SourceEditor()
    {
        AvaloniaXamlLoader.Load(this);
        input = this.FindControl<TextBox>("Input")!;
        position = this.FindControl<TextBlock>("Position")!;
        popup = this.FindControl<Popup>("Completions")!;
        suggestions = this.FindControl<ListBox>("Suggestions")!;
        input.TemplateApplied += (_, e) =>
        {
            if (presenter is not null)
            {
                presenter.PropertyChanged -= OnPresenterChanged;
            }
            presenter = e.NameScope.Find<TextPresenter>("PART_TextPresenter")!;
            presenter.PropertyChanged += OnPresenterChanged;
            lineNumbers = e.NameScope.Find<SourceLineNumbers>("LineNumbers")!;
            lineNumbers.Attach(presenter, e.NameScope.Find<ScrollViewer>("PART_ScrollViewer")!);
            UpdatePosition();
        };
        input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.TextProperty)
            {
                CloseCompletion();
                UpdatePosition();
            }
            else if (e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty ||
                     e.Property == TextBox.IsReadOnlyProperty)
            {
                CloseCompletion();
            }
        };
        input.AddHandler(KeyDownEvent, OnPreviewKey, RoutingStrategies.Tunnel);
        input.AddHandler(TextInputEvent, (_, _) => Complete(false), RoutingStrategies.Bubble, handledEventsToo: true);
        input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Back)
            {
                Complete(false);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        suggestions.DoubleTapped += (_, _) => Commit();
        input.LostFocus += (_, _) => CloseCompletion();
        DetachedFromVisualTree += (_, _) => CloseCompletion();
    }

    private void OnPresenterChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextPresenter.PreeditTextProperty)
        {
            CloseCompletion();
        }
    }

    private void UpdatePosition()
    {
        var text = input.Text ?? "";
        var prefix = text.AsSpan(0, Math.Clamp(input.CaretIndex, 0, text.Length));
        var row = prefix.Count('\n') + 1;
        var column = prefix.Length - prefix.LastIndexOf('\n');
        if (input.IsFocused && DataContext is StudioViewModel { ShowSource: true } model && input.Text == model.Source)
        {
            model.SelectSourceLine(row);
        }
        position.Text = $"{row} : {column}";
        lineNumbers?.Update(text.AsSpan().Count('\n') + 1, row);
    }

    internal void GoTo(int line, int column)
    {
        CloseCompletion();
        Dispatcher.UIThread.Post(() =>
        {
            var source = input.Text ?? "";
            var index = 0;
            for (var current = 1; current < line && index < source.Length; current++)
            {
                var breakAt = source.IndexOf('\n', index);
                index = breakAt < 0 ? source.Length : breakAt + 1;
            }
            input.Focus();
            input.CaretIndex = Math.Clamp(index + column - 1, 0, source.Length);
            input.SelectionStart = input.SelectionEnd = input.CaretIndex;
            input.ScrollToLine(Math.Clamp(line - 1, 0, source.AsSpan().Count('\n')));
        }, DispatcherPriority.Background);
    }

    private void OnComplete(object? sender, RoutedEventArgs e)
    {
        input.Focus();
        Complete(true);
    }

    private void OnPreviewKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
        {
            Complete(true);
            e.Handled = true;
            return;
        }
        if (!popup.IsOpen || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Up:
            case Key.Down:
                suggestions.SelectedIndex = Math.Clamp(suggestions.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, suggestions.ItemCount - 1);
                suggestions.ScrollIntoView(suggestions.SelectedIndex);
                break;
            case Key.Tab:
            case Key.Enter:
                e.Handled = Commit();
                return;
            case Key.Escape:
                CloseCompletion();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    internal void CloseCompletion()
    {
        if (completion is null)
        {
            return;
        }
        completion = null;
        popup.IsOpen = false;
        suggestions.ItemsSource = null;
    }

    private bool CanComplete => input.IsFocused && !input.IsReadOnly && input.SelectionStart == input.SelectionEnd &&
        string.IsNullOrEmpty(presenter?.PreeditText) && DataContext is not StudioViewModel { ShowSource: false };

    private void Complete(bool explicitRequest)
    {
        if (presenter is null || !CanComplete)
        {
            CloseCompletion();
            return;
        }
        var source = input.Text ?? "";
        var model = DataContext as StudioViewModel;
        var script = model?.Source == source ? model.Script : null;
        var result = SourceCompletionProvider.Complete(source, input.CaretIndex, script, explicitRequest);
        if (result is null)
        {
            CloseCompletion();
            return;
        }
        completion = result;
        suggestions.ItemsSource = result.Items;
        suggestions.SelectedIndex = 0;
        popup.PlacementTarget = presenter;
        var caret = presenter.CursorRectangle;
        popup.PlacementRect = caret.WithWidth(Math.Max(1, caret.Width));
        popup.IsOpen = true;
    }

    private bool Commit()
    {
        if (completion is not { } result || suggestions.SelectedItem is not string value || !CanComplete ||
            result.Caret != input.CaretIndex || result.Source != (input.Text ?? ""))
        {
            CloseCompletion();
            return false;
        }
        CloseCompletion();
        input.SelectionStart = result.Start;
        input.SelectionEnd = result.End;
        input.SelectedText = value;
        input.CaretIndex = result.Start + value.Length + result.ValueOffset.GetValueOrDefault();
        if (result.ValueOffset.HasValue)
        {
            Complete(false);
        }
        return true;
    }
}
