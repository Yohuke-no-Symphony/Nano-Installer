using System.Globalization;

namespace NanoInstaller.Core;

internal sealed class ExpressionParser(string source, int start = 0)
{
    private readonly ExpressionReader reader = new(source, start);
    private static string[] Comparisons { get; } = ["==", "!=", ">=", "<=", ">", "<"];

    internal int Position => reader.Index;

    internal ExpressionNode Parse(bool embedded = false)
    {
        var result = ReadOr(0);
        reader.SkipSpace();
        if (embedded ? !reader.Consume("}}") : Position != source.Length)
        {
            throw ExpressionError.Invalid(Position, embedded ? "Expected '}}'" : "Unexpected token");
        }
        return result;
    }

    private ExpressionNode ReadOr(int depth)
    {
        var left = ReadAnd(depth);
        while (reader.Consume("||"))
        {
            left = Operation("||", Position - 2, [left, ReadAnd(depth)]);
        }
        return left;
    }

    private ExpressionNode ReadAnd(int depth)
    {
        var left = Comparison(depth);
        while (reader.Consume("&&"))
        {
            left = Operation("&&", Position - 2, [left, Comparison(depth)]);
        }
        return left;
    }

    private ExpressionNode Comparison(int depth)
    {
        var left = Atom(depth);
        foreach (var op in Comparisons)
        {
            if (reader.Consume(op))
            {
                return Operation(op, Position - op.Length, [left, Atom(depth)]);
            }
        }
        return left;
    }

    private ExpressionNode Atom(int depth)
    {
        reader.SkipSpace();
        var offset = Position;
        if (depth > 64)
        {
            throw ExpressionError.Invalid(offset, "Expression nesting exceeds 64 levels");
        }
        if (reader.Consume("!"))
        {
            return Operation("!", offset, [Atom(depth + 1)]);
        }
        if (reader.Consume("("))
        {
            var group = ReadOr(depth + 1);
            Close();
            return group;
        }
        if (reader.Literal() is { } text)
        {
            return new(text, offset, ValueKind.Text);
        }
        var name = reader.Name();
        if (bool.TryParse(name, out var flag))
        {
            return new(flag.ToString(), offset, ValueKind.Boolean);
        }
        if (long.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return new(name, offset, ValueKind.Integer);
        }
        if (!reader.Consume("("))
        {
            return new(name, offset);
        }
        List<ExpressionNode> arguments = [];
        if (!reader.Consume(")"))
        {
            do
            {
                arguments.Add(ReadOr(depth + 1));
            }
            while (reader.Consume(","));
            Close();
        }
        return Operation(name.ToLowerInvariant(), offset, [.. arguments]);
    }

    private void Close()
    {
        if (!reader.Consume(")"))
        {
            throw ExpressionError.Invalid(Position, "Expected ')'");
        }
    }

    private static ExpressionNode Operation(string name, int offset, ExpressionNode[] arguments)
    {
        var height = arguments.Length == 0 ? 1 : 1 + arguments.Max(argument => argument.Height);
        if (height > 64)
        {
            throw ExpressionError.Invalid(offset, "Expression nesting exceeds 64 levels");
        }
        return new(name, offset, Arguments: arguments, Height: height);
    }
}
