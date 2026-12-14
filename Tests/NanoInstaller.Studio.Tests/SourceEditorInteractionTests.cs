using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio.Tests;

/// <summary>Exercises source completion through the editor's actual input and popup.</summary>
public sealed class SourceEditorInteractionTests
{
    /// <summary>Section suggestions scroll with the keyboard and narrow down from the first keystroke.</summary>
    [AvaloniaFact]
    public void CompleteSectionAndFirstFieldWithKeyboard()
    {
        WithEditor("", (window, model, input, popup, list) =>
        {
            Type(window, "[");
            Assert.True(popup.IsOpen);
            Assert.Contains("[Files.Item]", list.Items.Cast<string>());
            var last = list.ItemCount - 1;
            for (var index = 0; index < last; index++)
            {
                Press(window, Key.Down);
            }
            Assert.Equal(last, list.SelectedIndex);
            var row = list.ContainerFromIndex(last)!;
            var top = row.TranslatePoint(default, list)!.Value.Y;
            Assert.InRange(top, 0, list.Bounds.Height - row.Bounds.Height);
            Assert.True(input.IsFocused);
            Type(window, "se");
            Assert.Equal("[Setup]", Assert.Single(list.Items));
            Press(window, Key.Enter);
            Assert.Equal("[Setup]", model.Source);
            Press(window, Key.Enter);
            Type(window, "E");
            Assert.Equal("EntryPoint=", Assert.Single(list.Items));
            Press(window, Key.Tab);
            Assert.Equal("[Setup]\nEntryPoint=", model.Source.ReplaceLineEndings("\n"));
            Assert.False(popup.IsOpen);
        });
    }

    /// <summary>A partial key filters immediately and accepting it offers values without another keystroke.</summary>
    [AvaloniaFact]
    public void CompleteKeyThenValueAndUndoOneEdit()
    {
        WithEditor("[Setup]\n", (window, model, input, popup, list) =>
        {
            Type(window, "s");
            Assert.True(popup.IsOpen);
            Assert.Contains("Scope=", list.Items.Cast<string>());
            Assert.Contains("StartMenuShortcut=", list.Items.Cast<string>());
            Type(window, "c");
            Assert.Equal("Scope=", Assert.Single(list.Items));
            Press(window, Key.Back);
            Assert.Contains("StartMenuShortcut=", list.Items.Cast<string>());
            Type(window, "c");
            Press(window, Key.Tab);
            Assert.Equal("[Setup]\nScope=", model.Source);
            Assert.True(popup.IsOpen);
            Assert.Equal(2, list.ItemCount);
            Press(window, Key.Down);
            Assert.Equal(1, list.SelectedIndex);
            Press(window, Key.Up);
            Assert.Equal(0, list.SelectedIndex);
            Type(window, "a");
            var before = model.Source;
            Press(window, Key.Enter);
            Assert.False(popup.IsOpen);
            Assert.Equal("[Setup]\nScope=AllUsers", model.Source);
            Assert.Equal(model.Source.Length, input.CaretIndex);
            Assert.Equal("AllUsers", model.Fields.Single(field => field.Key == "Scope").Value);
            model.UndoCommand.Execute(null);
            Flush(window);
            Assert.Equal(before, input.Text);
            Assert.False(popup.IsOpen);
        });
    }

    /// <summary>Completing before an existing assignment preserves spacing and offers the next value.</summary>
    [AvaloniaTheory]
    [InlineData(" =  ", " =  CurrentUser")]
    [InlineData(" = \"\" ; keep", " = \"CurrentUser\" ; keep")]
    public void CompleteKeyBeforeExistingAssignment(string suffix, string expected)
    {
        const string prefix = "[Setup]\n  S";
        WithEditor(prefix + "pe" + suffix, (window, model, input, popup, _) =>
        {
            input.CaretIndex = prefix.Length;
            Type(window, "c");
            Press(window, Key.Tab);
            Assert.Equal("[Setup]\n  Scope" + suffix, model.Source);
            Assert.True(popup.IsOpen);
            Press(window, Key.Enter);
            Assert.Equal("[Setup]\n  Scope" + expected, model.Source);
        });
    }

    /// <summary>The visible popup tracks the caret instead of the top of the document.</summary>
    [AvaloniaFact]
    public void VariableSuggestionsFollowTheCaret()
    {
        const string prefix = "[Variables]\nProductVersion=1.2.3\nProductId=Demo\n\n[Setup]\nVersion=";
        WithEditor(prefix, (window, model, input, popup, _) =>
        {
            var presenter = Assert.Single(input.GetVisualDescendants().OfType<DslTextPresenter>());
            Type(window, "${");
            AssertPlacement();
            Type(window, "ProductV");
            AssertPlacement();
            Press(window, Key.Tab);
            Assert.Equal(prefix + "${ProductVersion}", model.Source);
            Assert.False(popup.IsOpen);

            void AssertPlacement()
            {
                Assert.True(popup.IsOpen);
                var location = popup.Child!.TranslatePoint(default, presenter)!.Value;
                var caret = presenter.CursorRectangle;
                Assert.InRange(Math.Abs(location.X - caret.X), 0, 1);
                Assert.InRange(Math.Abs(location.Y - caret.Bottom), 0, 1);
            }
        });
    }

    /// <summary>A fully typed value needs no confirmation before starting the next line.</summary>
    [AvaloniaTheory]
    [InlineData("[Setup]\nScope=CurrentUse", "r")]
    [InlineData("[Controls.Name]\nType=Tex", "t")]
    public void CompleteValueDoesNotConsumeEnter(string source, string last)
    {
        WithEditor(source, (window, model, _, popup, _) =>
        {
            Type(window, last);
            Assert.False(popup.IsOpen);
            Press(window, Key.Enter);
            Assert.Equal(source + last + "\n", model.Source.ReplaceLineEndings("\n"));
        });
    }

    /// <summary>The input method owns suggestions while composing text.</summary>
    [AvaloniaFact]
    public void PreeditSuspendsAutomaticAndManualCompletion()
    {
        WithEditor("[Setup]\nScope=", (window, model, input, popup, _) =>
        {
            var presenter = Assert.Single(input.GetVisualDescendants().OfType<DslTextPresenter>());
            Type(window, "C");
            Assert.True(popup.IsOpen);
            presenter.PreeditText = "中";
            Flush(window);
            Assert.False(popup.IsOpen);
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.False(popup.IsOpen);
            Assert.Equal("[Setup]\nScope=C", model.Source);
            presenter.PreeditText = "";
            Type(window, "u");
            Assert.True(popup.IsOpen);
        });
    }

    /// <summary>Manual requests keep focus in the editor and dismissing restores native line breaks.</summary>
    [AvaloniaFact]
    public void ManualCompletionAndEscapePreserveNormalEditing()
    {
        WithEditor("[Setup]\nScope=", (window, model, input, popup, _) =>
        {
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.True(popup.IsOpen);
            Press(window, Key.Escape);
            Assert.False(popup.IsOpen);
            Click(window, CompletionButton(window));
            Assert.True(input.IsFocused);
            Assert.True(popup.IsOpen);
            Press(window, Key.Escape);
            Press(window, Key.Enter);
            Assert.Equal("[Setup]\nScope=\n", model.Source.ReplaceLineEndings("\n"));
        });
    }

    /// <summary>Double-clicking a different row commits that row and leaves the caret after the value.</summary>
    [AvaloniaFact]
    public void DoubleClickCommitsPointedSuggestion()
    {
        WithEditor("[Setup]\nScope", (window, model, input, popup, list) =>
        {
            Type(window, "=");
            Assert.True(popup.IsOpen);
            var expected = Assert.IsType<string>(list.Items[1]);
            var row = list.ContainerFromIndex(1)!;
            Click(window, row);
            Click(window, row);
            Assert.Equal("[Setup]\nScope=" + expected, model.Source);
            Assert.Equal(model.Source.Length, input.CaretIndex);
            Assert.False(popup.IsOpen);
        });
    }

    /// <summary>Moving the insertion point or selecting text invalidates the previous replacement range.</summary>
    [AvaloniaFact]
    public void NavigationAndSelectionDismissStaleSuggestions()
    {
        WithEditor("[Setup]\nScope=\n[Files.App]\nSource=", (window, model, input, popup, _) =>
        {
            Assert.Equal("Files.App", model.Section);
            model.Select("Setup");
            Flush(window);
            Assert.Equal(0, input.CaretIndex);
            model.Fields.Single(field => field.Key == "Scope").Navigate.Execute(null);
            Flush(window);
            Press(window, Key.End);
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.True(popup.IsOpen);
            Press(window, Key.Left);
            Assert.False(popup.IsOpen);
            Press(window, Key.End);
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.True(popup.IsOpen);
            input.SelectionStart = input.CaretIndex - 1;
            Flush(window);
            Assert.False(popup.IsOpen);
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.False(popup.IsOpen);
            Assert.Equal("=", input.SelectedText);
        });
    }

    /// <summary>Focus, read-only and mode changes cannot leave an active or pending completion behind.</summary>
    [AvaloniaFact]
    public void CompletionRequiresAnActiveWritableSourceView()
    {
        WithEditor("[Setup]\nScope=", (window, model, input, popup, _) =>
        {
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.True(popup.IsOpen);
            Assert.True(CompletionButton(window).Focus());
            Flush(window);
            Assert.False(popup.IsOpen);
            input.Focus();
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.True(popup.IsOpen);
            model.Busy = true;
            Flush(window);
            Assert.False(popup.IsOpen);
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.False(popup.IsOpen);
            model.Busy = false;
            model.Split = true;
            Press(window, Key.Space, RawInputModifiers.Control);
            Assert.True(popup.IsOpen);
            model.Mode = 1;
            Flush(window);
            Assert.True(model.ShowSource);
            Assert.False(popup.IsOpen);
            input.Focus();
            window.KeyTextInput("A");
            model.Mode = 0;
            Flush(window);
            Assert.False(popup.IsOpen);
            Assert.Equal("[Setup]\nScope=A", model.Source);
        });
    }

    private static void WithEditor(string source, Action<Window, StudioViewModel, TextBox, Popup, ListBox> test)
    {
        using var model = new StudioViewModel();
        model.Source = source;
        model.Mode = 2;
        using var pane = new EditorPane(model);
        var window = new Window { Content = pane, Width = 800, Height = 480 };
        try
        {
            window.Show();
            Flush(window);
            var editor = pane.FindControl<SourceEditor>("SourceArea")!;
            var input = editor.FindControl<TextBox>("Input")!;
            input.Focus();
            input.CaretIndex = source.Length;
            Flush(window);
            test(window, model, input, editor.FindControl<Popup>("Completions")!, editor.FindControl<ListBox>("Suggestions")!);
        }
        finally
        {
            window.Close();
        }
    }

    private static Button CompletionButton(Window window)
    {
        var editor = window.GetVisualDescendants().OfType<SourceEditor>().Single();
        return editor.GetVisualDescendants().OfType<Button>().Single(button => button.Content is string);
    }

    private static void Type(Window window, string text)
    {
        window.KeyTextInput(text);
        Flush(window);
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Flush(window);
    }

    private static void Click(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Flush(window);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
