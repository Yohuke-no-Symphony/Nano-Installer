using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NanoInstaller.Compiler;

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
    private int replaceStart;
    private int replaceEnd;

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
            presenter = e.NameScope.Find<TextPresenter>("PART_TextPresenter")!;
            lineNumbers = e.NameScope.Find<SourceLineNumbers>("LineNumbers")!;
            lineNumbers.Attach(presenter, e.NameScope.Find<ScrollViewer>("PART_ScrollViewer")!);
            UpdatePosition();
        };
        input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.TextProperty)
            {
                UpdatePosition();
            }
        };
        input.AddHandler(KeyDownEvent, OnPreviewKey, RoutingStrategies.Tunnel);
        input.AddHandler(TextInputEvent, (_, _) =>
            Dispatcher.UIThread.Post(() => Complete(false), DispatcherPriority.Background), RoutingStrategies.Tunnel);
        suggestions.DoubleTapped += (_, _) => Commit();
        input.LostFocus += (_, _) => popup.IsOpen = false;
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
        if (e.Key == Key.Space && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Complete(true);
            e.Handled = true;
            return;
        }
        if (!popup.IsOpen)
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
                Commit();
                break;
            case Key.Escape:
                popup.IsOpen = false;
                break;
            default:
                popup.IsOpen = false;
                return;
        }
        e.Handled = true;
    }

    private void Complete(bool explicitRequest)
    {
        if (presenter is null || input.IsReadOnly || !input.IsFocused)
        {
            return;
        }
        var text = input.Text ?? "";
        var end = Math.Clamp(input.CaretIndex, 0, text.Length);
        var prefix = text[..end];
        var start = prefix.LastIndexOf('\n') + 1;
        var typed = prefix[start..].TrimStart();
        var header = typed.StartsWith('[');
        if (!explicitRequest && typed.Length < (header ? 1 : 2))
        {
            popup.IsOpen = false;
            return;
        }
        var previous = prefix[..start].Split('\n').LastOrDefault(line => line.TrimStart().StartsWith('['));
        var lastSection = previous?.TrimStart(' ', '\t', '[').Split(']')[0].Trim();
        var script = (DataContext as StudioViewModel)?.Script;
        var assignment = typed.IndexOf('=');
        IEnumerable<string> options;
        if (assignment >= 0)
        {
            var key = typed[..assignment].Trim();
            typed = typed[(assignment + 1)..].TrimStart();
            options = lastSection is null || script is null ? [] :
                ProjectOutline.EditorChoices(script, lastSection, key).Where(option => option.Length != 0);
        }
        else if (header || lastSection is null)
        {
            options = ProjectOutline.Groups.Select(group => ProjectOutline.Multiple.Contains(group) ? $"[{group}.Item]" : $"[{group}]");
        }
        else
        {
            options = (script == null ? ProjectCompiler.Fields(ProjectOutline.Group(lastSection)) :
                ProjectOutline.Fields(script, lastSection)).Select(key => key + "=");
        }
        var matches = options.Where(option => option.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0)
        {
            popup.IsOpen = false;
            return;
        }
        replaceStart = end - typed.Length;
        replaceEnd = end;
        suggestions.ItemsSource = matches;
        suggestions.SelectedIndex = 0;
        popup.PlacementTarget = presenter;
        popup.PlacementRect = presenter.CursorRectangle;
        popup.IsOpen = true;
    }

    private void Commit()
    {
        if (suggestions.SelectedItem is string value)
        {
            input.SelectionStart = replaceStart;
            input.SelectionEnd = replaceEnd;
            input.SelectedText = value;
            input.CaretIndex = replaceStart + value.Length;
        }
        popup.IsOpen = false;
    }
}
