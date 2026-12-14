using System.Globalization;
using System.Text;

namespace NanoInstaller.Core;

/// <summary>Evaluates declarative conditions without invoking scripts, reflection or external processes.</summary>
public sealed class ConditionEvaluator
{
    private const int MAX_DEPTH = 64;
    private readonly string expression;
    private readonly IReadOnlyDictionary<string, string> variables;
    private readonly ISet<string>? references;
    private int index;

    private ConditionEvaluator(string expression, IReadOnlyDictionary<string, string> variables, ISet<string>? references)
    {
        this.expression = expression;
        this.variables = variables;
        this.references = references;
    }

    /// <summary>Evaluates a complete condition, including lookup checks in both sides of boolean operators.</summary>
    public static bool Evaluate(string? expression, IReadOnlyDictionary<string, string> variables) =>
        Evaluate(expression, variables, null);

    /// <summary>Collects the referenced identifiers while checking both sides of the condition.</summary>
    public static bool Evaluate(string? expression, IReadOnlyDictionary<string, string> variables, ISet<string>? references)
    {
        ArgumentNullException.ThrowIfNull(variables);
        if (string.IsNullOrWhiteSpace(expression))
        {
            return true;
        }
        var evaluator = new ConditionEvaluator(expression, variables, references);
        var result = evaluator.ReadOr(0);
        evaluator.SkipSpace();
        if (evaluator.index != expression.Length)
        {
            throw Error(new("Diagnostic.ConditionToken", "Unexpected token at column {0}.", evaluator.index + 1));
        }
        return result;
    }

    private bool ReadOr(int depth)
    {
        var result = ReadAnd(depth);
        while (Consume("||"))
        {
            result |= ReadAnd(depth);
        }
        return result;
    }

    private bool ReadAnd(int depth)
    {
        var result = ReadAtom(depth);
        while (Consume("&&"))
        {
            result &= ReadAtom(depth);
        }
        return result;
    }

    private bool ReadAtom(int depth)
    {
        if (depth > MAX_DEPTH)
        {
            throw Error(new("Diagnostic.ConditionDepth", "Condition nesting exceeds 64 levels at column {0}.", index + 1));
        }
        if (Consume("!"))
        {
            return !ReadAtom(depth + 1);
        }
        if (Consume("("))
        {
            var value = ReadOr(depth + 1);
            if (!Consume(")"))
            {
                throw Error(new("Diagnostic.ConditionParenthesis", "Expected ')' at column {0}.", index + 1));
            }
            return value;
        }
        var left = ReadValue();
        if (Consume("=="))
        {
            return string.Equals(left, ReadValue(), StringComparison.OrdinalIgnoreCase);
        }
        if (Consume("!="))
        {
            return !string.Equals(left, ReadValue(), StringComparison.OrdinalIgnoreCase);
        }
        if (Consume(">="))
        {
            return Integer(left) >= Integer(ReadValue());
        }
        if (Consume("<="))
        {
            return Integer(left) <= Integer(ReadValue());
        }
        if (Consume(">"))
        {
            return Integer(left) > Integer(ReadValue());
        }
        if (Consume("<"))
        {
            return Integer(left) < Integer(ReadValue());
        }
        return bool.TryParse(left, out var result) ? result : throw Error(
            new("Diagnostic.ConditionBoolean", "Expected a boolean value or comparison at column {0}.", index + 1));
    }

    private string ReadValue()
    {
        SkipSpace();
        if (index < expression.Length && expression[index] is '\'' or '"')
        {
            var quote = expression[index++];
            var value = new StringBuilder();
            while (index < expression.Length)
            {
                var character = expression[index++];
                if (character == quote)
                {
                    if (index == expression.Length || expression[index] != quote)
                    {
                        return value.ToString();
                    }
                    index++;
                }
                value.Append(character);
            }
            throw Error(new("Diagnostic.ConditionString", "Unterminated string at column {0}.", index + 1));
        }
        var start = index;
        while (index < expression.Length &&
               (char.IsAsciiLetterOrDigit(expression[index]) || expression[index] is '-' or '_' or '.'))
        {
            index++;
        }
        if (index == start)
        {
            throw Error(new("Diagnostic.ConditionOperand", "Expected variable or literal at column {0}.", index + 1));
        }
        var name = expression[start..index];
        if (bool.TryParse(name, out _) || long.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return name;
        }
        references?.Add(name);
        if (variables.TryGetValue(name, out var valueText))
        {
            return valueText;
        }
        foreach (var pair in variables)
        {
            if (string.Equals(name, pair.Key, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }
        throw Error(new("Diagnostic.ConditionVariable", "Unknown variable '{0}' at column {1}.", name, index + 1));
    }

    private long Integer(string value)
    {
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number : throw Error(
                new("Diagnostic.ConditionInteger", "Ordering requires integer operands at column {0}.", index + 1));
    }

    private bool Consume(string token)
    {
        SkipSpace();
        if (!expression.AsSpan(index).StartsWith(token, StringComparison.Ordinal))
        {
            return false;
        }
        index += token.Length;
        return true;
    }

    private void SkipSpace()
    {
        while (index < expression.Length && char.IsWhiteSpace(expression[index]))
        {
            index++;
        }
    }

    private static FormatException Error(DiagnosticMessage message) =>
        message.CreateException(text => new FormatException(text));
}
