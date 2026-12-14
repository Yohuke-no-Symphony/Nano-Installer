using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal static class ScriptDiagnostics
{
    internal static ScriptException Error(this ScriptDocument script, string section, string? key, DiagnosticMessage detail,
        string code = "NS200", Exception? inner = null)
    {
        var line = script.Find(section, key) ?? script.Find(section);
        var context = key is null ? $"[{section}]" : $"[{section}] {key}";
        return new(code, line?.Line ?? 1, line is { ValueColumn: > 0 } ? line.ValueColumn : line?.Column ?? 1,
            detail with { Context = context }, inner);
    }

    internal static ScriptException WrapError(this ScriptDocument script, string section, string key, string code, Exception error,
        ProjectVariables? variables = null)
    {
        var detail = DiagnosticMessage.From(error) ?? new DiagnosticMessage("Diagnostic.ExternalError", "{0}", error.Message);
        var failure = script.Error(section, key, detail, code, error);
        if (error.Data["ExpressionOffset"] is not int offset || script.Find(section, key) is not { } field)
        {
            return failure;
        }
        if (variables != null)
        {
            offset = variables.SourceOffset(field.Value!, offset);
        }
        var column = field.ValueColumn + offset;
        if (field.ValueLength > 0 && field.Text[field.ValueColumn - 1] == '"')
        {
            column += 1 + field.Value!.Take(offset).Count(character => character == '"');
        }
        return new(code, failure.Line, column, failure.Diagnostic!, error);
    }
}
