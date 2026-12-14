namespace NanoInstaller.Core;

internal static class ExpressionError
{
    internal static FormatException At(int offset, DiagnosticMessage message)
    {
        var error = message.CreateException(text => new FormatException(text));
        error.Data["ExpressionOffset"] = offset;
        return error;
    }

    internal static FormatException Invalid(int offset, string detail) =>
        At(offset, new("Diagnostic.Expression", "{0} at column {1}.", detail, offset + 1));

    internal static FormatException Unknown(string name, int offset) =>
        At(offset, new("Diagnostic.ConditionVariable", "Unknown variable '{0}' at column {1}.", name, offset + name.Length + 1));
}
