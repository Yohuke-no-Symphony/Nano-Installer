using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace NanoInstaller.Studio;

internal sealed class DslTextSource : ITextSource
{
    private static readonly IBrush section = Brush.Parse("#784ABC");
    private static readonly IBrush key = Brush.Parse("#2452A9");
    private static readonly IBrush value = Brush.Parse("#0B705A");
    private static readonly IBrush comment = Brush.Parse("#77849F");
    private static readonly IBrush darkSection = Brush.Parse("#C7A2FF");
    private static readonly IBrush darkKey = Brush.Parse("#91BAFF");
    private static readonly IBrush darkValue = Brush.Parse("#72DBBF");
    private static readonly IBrush darkComment = Brush.Parse("#A2ADC1");

    private readonly string text;
    private readonly TextRunProperties sectionStyle;
    private readonly TextRunProperties keyStyle;
    private readonly TextRunProperties valueStyle;
    private readonly TextRunProperties commentStyle;

    internal DslTextSource(string text, Typeface typeface, double fontSize, IBrush? foreground, bool dark)
    {
        this.text = text;
        Default = Style(foreground);
        sectionStyle = Style(dark ? darkSection : section);
        keyStyle = Style(dark ? darkKey : key);
        valueStyle = Style(dark ? darkValue : value);
        commentStyle = Style(dark ? darkComment : comment);

        TextRunProperties Style(IBrush? brush) => new GenericTextRunProperties(typeface, fontSize, foregroundBrush: brush);
    }

    internal TextRunProperties Default { get; }

    /// <inheritdoc />
    public TextRun? GetTextRun(int textSourceIndex)
    {
        if (textSourceIndex >= text.Length)
        {
            return null;
        }
        var start = text.AsSpan(0, textSourceIndex).LastIndexOfAny('\r', '\n') + 1;
        var length = text.AsSpan(textSourceIndex).IndexOfAny('\r', '\n');
        var end = length < 0 ? text.Length : textSourceIndex + length;
        var line = text.AsSpan(start, end - start);
        if (end < text.Length)
        {
            end += text.AsSpan(end).StartsWith("\r\n") ? 2 : 1;
        }
        var trimmed = line.TrimStart();
        var style = Default;
        if (trimmed.StartsWith("["))
        {
            style = sectionStyle;
        }
        else if (trimmed is [';' or '#', ..])
        {
            style = commentStyle;
        }
        else
        {
            var split = line.IndexOf('=');
            if (split > 0)
            {
                var equal = start + split;
                if (textSourceIndex < equal)
                {
                    style = keyStyle;
                    end = equal;
                }
                else if (textSourceIndex == equal && split + 1 < line.Length)
                {
                    end = equal + 1;
                }
                else if (textSourceIndex > equal)
                {
                    style = valueStyle;
                }
            }
        }
        return new TextCharacters(text[textSourceIndex..end], style);
    }
}
