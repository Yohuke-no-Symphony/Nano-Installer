using System.Text;

namespace NanoInstaller.Core;

internal sealed class TextTemplate
{
    private readonly List<ExpressionNode> parts = [];

    internal TextTemplate(string text)
    {
        var literal = new StringBuilder();
        var index = 0;
        while (index < text.Length)
        {
            if (text.AsSpan(index).StartsWith("{{{{") || text.AsSpan(index).StartsWith("}}}}"))
            {
                literal.Append(text, index, 2);
                index += 4;
            }
            else if (text.AsSpan(index).StartsWith("{{"))
            {
                if (literal.Length > 0)
                {
                    parts.Add(new(literal.ToString(), index, ValueKind.Text));
                    literal.Clear();
                }
                var parser = new ExpressionParser(text, index + 2);
                parts.Add(parser.Parse(embedded: true));
                index = parser.Position;
            }
            else
            {
                literal.Append(text[index++]);
            }
        }
        if (literal.Length > 0)
        {
            parts.Add(new(literal.ToString(), index, ValueKind.Text));
        }
    }

    internal void Check(Func<string, int, ValueKind> lookup)
    {
        foreach (var part in parts)
        {
            part.Check(lookup);
        }
    }

    internal string Render(Func<string, string> lookup)
    {
        var result = new StringBuilder();
        foreach (var part in parts)
        {
            ExpressionFunctions.Append(result, part.Evaluate(lookup));
        }
        return result.ToString();
    }
}
