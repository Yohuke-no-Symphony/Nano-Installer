using System.Globalization;

namespace NanoInstaller.Core;

internal sealed record ExpressionNode(string Token, int Offset, ValueKind? Literal = null,
    ExpressionNode[]? Arguments = null, int Height = 0)
{
    internal ValueKind Check(Func<string, int, ValueKind> lookup)
    {
        if (Arguments == null)
        {
            return Literal ?? lookup(Token, Offset);
        }
        var kinds = Arguments.Select(argument => argument.Check(lookup)).ToArray();
        return Token switch
        {
            "!" when kinds is [ValueKind.Boolean] => ValueKind.Boolean,
            "&&" or "||" when kinds is [ValueKind.Boolean, ValueKind.Boolean] => ValueKind.Boolean,
            "==" or "!=" when kinds[0] == kinds[1] => ValueKind.Boolean,
            ">" or "<" or ">=" or "<=" when kinds is [ValueKind.Integer, ValueKind.Integer] => ValueKind.Boolean,
            "if" when kinds is [ValueKind.Boolean, var yes, var no] && yes == no => yes,
            "path" or "join" when kinds.Length >= 2 && kinds.All(item => item == ValueKind.Text) => ValueKind.Text,
            "formatbytes" when kinds is [ValueKind.Integer] => ValueKind.Text,
            _ => throw ExpressionError.Invalid(Offset, $"Unknown operation or invalid arguments for '{Token}'")
        };
    }

    internal string Evaluate(Func<string, string> lookup)
    {
        if (Arguments == null)
        {
            return Literal == null ? lookup(Token) : Token;
        }
        string Value(int index) => Arguments[index].Evaluate(lookup);
        bool Flag(int index) => bool.Parse(Value(index));
        long Number(int index) => long.Parse(Value(index), CultureInfo.InvariantCulture);
        return Token switch
        {
            "!" => (!Flag(0)).ToString(),
            "&&" => (Flag(0) && Flag(1)).ToString(),
            "||" => (Flag(0) || Flag(1)).ToString(),
            "==" => string.Equals(Value(0), Value(1), StringComparison.OrdinalIgnoreCase).ToString(),
            "!=" => (!string.Equals(Value(0), Value(1), StringComparison.OrdinalIgnoreCase)).ToString(),
            ">" => (Number(0) > Number(1)).ToString(),
            "<" => (Number(0) < Number(1)).ToString(),
            ">=" => (Number(0) >= Number(1)).ToString(),
            "<=" => (Number(0) <= Number(1)).ToString(),
            "if" => Flag(0) ? Value(1) : Value(2),
            "formatbytes" => ExpressionFunctions.FormatBytes(Number(0)),
            "path" or "join" => ExpressionFunctions.Combine(Token, Value(0),
                Arguments.Skip(1).Select(argument => argument.Evaluate(lookup))),
            _ => throw ExpressionError.Invalid(Offset, $"Unknown function '{Token}'")
        };
    }

    internal void RequireBoolean(ValueKind kind)
    {
        if (kind != ValueKind.Boolean)
        {
            throw ExpressionError.Invalid(Offset, "Expected a boolean condition");
        }
    }
}
