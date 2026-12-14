using System.Text;

namespace NanoInstaller.Core;

internal sealed class ExpressionReader(string source, int start)
{
    internal int Index { get; private set; } = start;

    internal void SkipSpace()
    {
        while (Index < source.Length && char.IsWhiteSpace(source[Index]))
        {
            Index++;
        }
    }

    internal bool Consume(string token)
    {
        SkipSpace();
        if (!source.AsSpan(Index).StartsWith(token, StringComparison.Ordinal))
        {
            return false;
        }
        Index += token.Length;
        return true;
    }

    internal string? Literal()
    {
        SkipSpace();
        if (Index == source.Length || source[Index] is not ('\'' or '"'))
        {
            return null;
        }
        var quote = source[Index++];
        var buffer = new StringBuilder();
        while (Index < source.Length)
        {
            var next = source[Index++];
            if (next == quote)
            {
                if (Index == source.Length || source[Index] != quote)
                {
                    return buffer.ToString();
                }
                Index++;
            }
            buffer.Append(next);
        }
        throw ExpressionError.At(Index, new("Diagnostic.ConditionString", "Unterminated string at column {0}.", Index + 1));
    }

    internal string Name()
    {
        var offset = Index;
        while (Index < source.Length && (char.IsAsciiLetterOrDigit(source[Index]) || source[Index] is '-' or '_' or '.'))
        {
            Index++;
        }
        if (offset == Index)
        {
            throw ExpressionError.At(Index, new("Diagnostic.ConditionOperand", "Expected variable or literal at column {0}.", Index + 1));
        }
        return source[offset..Index];
    }
}
