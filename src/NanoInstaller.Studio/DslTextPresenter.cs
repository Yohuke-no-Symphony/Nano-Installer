using Avalonia;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;

namespace NanoInstaller.Studio;

/// <summary>Colors the editable DSL while retaining native caret, selection and IME behavior.</summary>
public sealed class DslTextPresenter : TextPresenter
{
    private TextRunCache? runCache;
    private string? cachedText;

    /// <summary>Keeps the syntax palette in sync with the editor theme.</summary>
    public DslTextPresenter()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateTextLayout();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == SelectionStartProperty || change.Property == SelectionEndProperty)
        {
            // TextPresenter draws the selection background separately from the colored glyphs.
            InvalidateVisual();
            return;
        }
        base.OnPropertyChanged(change);
    }

    /// <inheritdoc />
    protected override TextLayout CreateTextLayout()
    {
        if (string.IsNullOrEmpty(Text) || !string.IsNullOrEmpty(PreeditText))
        {
            return base.CreateTextLayout();
        }
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var source = new DslTextSource(Text, typeface, FontSize, Foreground, ActualThemeVariant == ThemeVariant.Dark);
        var paragraph = new GenericTextParagraphProperties(source.Default, lineHeight: LineHeight, letterSpacing: LetterSpacing);
        cachedText = Text;
#pragma warning disable CS0618 // Avalonia 12.1.6 marks the TextRunCache API as preview in its reference assembly.
        return new(source, paragraph, textRunCache: runCache ??= new());
    }

    /// <inheritdoc />
    protected override void InvalidateTextLayout()
    {
        if (cachedText is not null && Text is { Length: > 0 } text && text != cachedText)
        {
            var common = text.AsSpan().CommonPrefixLength(cachedText);
            var previousBreak = text.AsSpan(0, common).TrimEnd('\r').LastIndexOfAny('\r', '\n');
            runCache?.InvalidateFrom(previousBreak + 1);
        }
        else
        {
            runCache?.Invalidate();
        }
        cachedText = null;
        base.InvalidateTextLayout();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        runCache?.Dispose();
#pragma warning restore CS0618
        runCache = null;
        cachedText = null;
        base.OnDetachedFromVisualTree(e);
    }
}
