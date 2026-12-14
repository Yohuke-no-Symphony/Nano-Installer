using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Avalonia.Styling;

namespace NanoInstaller.Studio;

/// <summary>Colors the editable DSL while retaining native caret, selection and IME behavior.</summary>
public sealed class DslTextPresenter : TextPresenter
{
    private static readonly IBrush section = Brush.Parse("#784ABC");
    private static readonly IBrush key = Brush.Parse("#2452A9");
    private static readonly IBrush value = Brush.Parse("#0B705A");
    private static readonly IBrush comment = Brush.Parse("#77849F");

    private static readonly IBrush darkSection = Brush.Parse("#C7A2FF");
    private static readonly IBrush darkKey = Brush.Parse("#91BAFF");
    private static readonly IBrush darkValue = Brush.Parse("#72DBBF");
    private static readonly IBrush darkComment = Brush.Parse("#A2ADC1");

    /// <inheritdoc />
    protected override TextLayout CreateTextLayout()
    {
        if (string.IsNullOrEmpty(Text) || !string.IsNullOrEmpty(PreeditText) || SelectionStart != SelectionEnd)
        {
            return base.CreateTextLayout();
        }
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var styles = new List<ValueSpan<TextRunProperties>>();
        var offset = 0;
        foreach (var line in Text.Split('\n'))
        {
            var trimmed = line.TrimStart();
            var split = line.IndexOf('=');
            if (trimmed.StartsWith('['))
            {
                Add(0, line.Length, dark ? darkSection : section);
            }
            else if (trimmed.StartsWith(';') || trimmed.StartsWith('#'))
            {
                Add(0, line.Length, dark ? darkComment : comment);
            }
            else if (split > 0)
            {
                Add(0, split, dark ? darkKey : key);
                Add(split + 1, line.Length - split - 1, dark ? darkValue : value);
            }
            offset += line.Length + 1;
        }
        return new(Text, typeface, FontSize, Foreground, lineHeight: LineHeight, textStyleOverrides: styles, textRunCache: null);

        void Add(int start, int count, IBrush color)
        {
            if (count > 0)
            {
                styles.Add(new(offset + start, count, new GenericTextRunProperties(typeface, FontSize, foregroundBrush: color)));
            }
        }
    }
}
