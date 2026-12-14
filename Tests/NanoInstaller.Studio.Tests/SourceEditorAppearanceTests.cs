using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks the source editor's themed surface and native text cursor.</summary>
public sealed class SourceEditorAppearanceTests
{
    /// <summary>Focus, selection and pointer changes preserve the editor background and bounds.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SourceSurfaceStaysBorderlessAcrossInputStates(bool dark)
    {
        var editor = new SourceEditor();
        var window = new Window
        {
            Content = editor, Width = 600, Height = 320,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        try
        {
            window.Show();
            var input = editor.FindControl<TextBox>("Input")!;
            input.Text = "[Setup]\nScope=CurrentUser";
            window.UpdateLayout();
            var surface = Assert.Single(input.GetVisualChildren().OfType<Border>());
            var presenter = Assert.Single(input.GetVisualDescendants().OfType<DslTextPresenter>());
            var background = editor.FindResource(editor.ActualThemeVariant, "StudioSurface");
            var origin = presenter.TranslatePoint(default, window);
            Assert.NotNull(background);
            Assert.NotNull(origin);
            AssertSurface();
            window.MouseMove(presenter.TranslatePoint(new Point(4, 4), window)!.Value);
            Assert.True(input.IsPointerOver);
            AssertSurface();
            Assert.True(input.Focus(NavigationMethod.Tab));
            AssertSurface();
            var layout = presenter.TextLayout;
            var headerColor = layout.TextLines[0].TextRuns[0].Properties!.ForegroundBrush;
            var keyColor = layout.TextLines[1].TextRuns[0].Properties!.ForegroundBrush;
            var valueColor = layout.TextLines[1].TextRuns[^1].Properties!.ForegroundBrush;
            Assert.NotEqual(keyColor, valueColor);
            Assert.NotEqual(presenter.Foreground, valueColor);
            input.SelectionStart = input.Text.Length;
            input.SelectionEnd = input.Text.IndexOf('=') + 1;
            AssertSurface();
            Assert.Equal("CurrentUser", input.SelectedText);
            Assert.Same(valueColor, presenter.TextLayout.TextLines[1].TextRuns[^1].Properties!.ForegroundBrush);
            Assert.Same(layout, presenter.TextLayout);
            input.SelectAll();
            Assert.Equal(input.Text, input.SelectedText);
            Assert.NotNull(presenter.SelectionBrush);
            AssertSurface();
            Assert.Same(headerColor, presenter.TextLayout.TextLines[0].TextRuns[0].Properties!.ForegroundBrush);
            Assert.Same(keyColor, presenter.TextLayout.TextLines[1].TextRuns[0].Properties!.ForegroundBrush);
            Assert.Same(layout, presenter.TextLayout);
            window.MouseMove(new(-1, -1));
            Assert.True(Assert.Single(editor.GetVisualDescendants().OfType<Button>()).Focus());
            Assert.False(input.IsFocused);
            AssertSurface();

            void AssertSurface()
            {
                window.UpdateLayout();
                Assert.Same(background, surface.Background);
                Assert.Equal(new Thickness(0), surface.BorderThickness);
                Assert.Null(input.FocusAdorner);
                Assert.Equal(origin, presenter.TranslatePoint(default, window));
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Edits reuse complete lines before the change and refresh all affected text and colors.</summary>
    [AvaloniaFact]
    public void ReusesOnlyUnchangedLinesWithTheSameTheme()
    {
        var editor = new SourceEditor();
        var window = new Window { Content = editor, Width = 600, Height = 320, RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            window.Show();
            var input = editor.FindControl<TextBox>("Input")!;
            const string prefix = "[Setup]\r\nName=测试🌱\r\n\r\n";
            input.Text = prefix + "Scope=CurrentUser";
            window.UpdateLayout();
            var presenter = Assert.Single(input.GetVisualDescendants().OfType<DslTextPresenter>());
            var header = presenter.TextLayout.TextLines[0].TextRuns[0].Properties!;
            var keyColor = presenter.TextLayout.TextLines[3].TextRuns[0].Properties!.ForegroundBrush;
            input.Text = prefix + ";cope=CurrentUser";
            window.UpdateLayout();
            var lines = presenter.TextLayout.TextLines;
            Assert.Equal(4, lines.Count);
            Assert.Equal(2, lines[1].NewLineLength);
            Assert.Equal(2, lines[2].NewLineLength);
            Assert.Equal(prefix.Length, lines[3].FirstTextSourceIndex);
            Assert.NotEqual(keyColor, lines[3].TextRuns[0].Properties!.ForegroundBrush);
            Assert.Same(header, lines[0].TextRuns[0].Properties);
            input.Text = "[Setup]\r\nName=测试🌱!\nScope=AllUsers";
            window.UpdateLayout();
            lines = presenter.TextLayout.TextLines;
            Assert.Equal(3, lines.Count);
            Assert.Equal(input.Text.IndexOf("Scope", StringComparison.Ordinal), lines[2].FirstTextSourceIndex);
            Assert.Same(keyColor, lines[2].TextRuns[0].Properties!.ForegroundBrush);
            window.RequestedThemeVariant = ThemeVariant.Dark;
            window.UpdateLayout();
            Assert.NotEqual(header.ForegroundBrush, presenter.TextLayout.TextLines[0].TextRuns[0].Properties!.ForegroundBrush);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The code and empty viewport use the text cursor without affecting the gutter or scroll bars.</summary>
    [AvaloniaFact]
    public void IBeamCoversOnlyTheTextViewport()
    {
        var editor = new SourceEditor();
        var window = new Window { Content = editor, Width = 600, Height = 320 };
        try
        {
            window.Show();
            var input = editor.FindControl<TextBox>("Input")!;
            input.Text = "[Setup]";
            window.UpdateLayout();
            var presenter = Assert.Single(input.GetVisualDescendants().OfType<DslTextPresenter>());
            var viewport = Assert.Single(input.GetVisualDescendants().OfType<ScrollContentPresenter>());
            var gutter = Assert.Single(input.GetVisualDescendants().OfType<SourceLineNumbers>());
            var iBeam = nameof(StandardCursorType.Ibeam);
            Assert.Equal(iBeam, CursorAt(presenter, new(4, 4)));
            Assert.Equal(iBeam, CursorAt(viewport, new(viewport.Bounds.Width / 2, 4)));
            Assert.Equal(iBeam, CursorAt(viewport, new(4, viewport.Bounds.Height / 2)));
            Assert.NotEqual(iBeam, CursorAt(gutter, new(4, 4)));
            Assert.All(input.GetVisualDescendants().OfType<ScrollBar>(), bar => Assert.NotEqual(iBeam, bar.Cursor?.ToString()));

            string? CursorAt(Visual visual, Point position)
            {
                var point = visual.TranslatePoint(position, window)!.Value;
                window.MouseMove(point);
                return window.InputHitTest(point)!.Cursor?.ToString();
            }
        }
        finally
        {
            window.Close();
        }
    }
}
