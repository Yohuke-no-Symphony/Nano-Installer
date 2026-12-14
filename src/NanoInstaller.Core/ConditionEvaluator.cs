using System.Globalization;

namespace NanoInstaller.Core;

/// <summary>Evaluates a standalone condition with the shared expression grammar.</summary>
public static class ConditionEvaluator
{
    /// <summary>Checks and evaluates a condition against the supplied variable values.</summary>
    public static bool Evaluate(string? expression, IReadOnlyDictionary<string, string> variables) =>
        Evaluate(expression, variables, null);

    /// <summary>Collects references from all branches, including short-circuited operands.</summary>
    public static bool Evaluate(string? expression, IReadOnlyDictionary<string, string> variables, ISet<string>? references)
    {
        ArgumentNullException.ThrowIfNull(variables);
        if (string.IsNullOrWhiteSpace(expression))
        {
            return true;
        }
        var values = new Dictionary<string, string>(variables, StringComparer.OrdinalIgnoreCase);
        var node = new ExpressionParser(expression).Parse();
        node.RequireBoolean(node.Check((name, offset) =>
        {
            references?.Add(name);
            return values.TryGetValue(name, out var value) ? Infer(value) : throw ExpressionError.Unknown(name, offset);
        }));
        return bool.Parse(node.Evaluate(name => values[name]));
    }

    internal static ValueKind Infer(string value) =>
        bool.TryParse(value, out _) ? ValueKind.Boolean :
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? ValueKind.Integer : ValueKind.Text;
}
