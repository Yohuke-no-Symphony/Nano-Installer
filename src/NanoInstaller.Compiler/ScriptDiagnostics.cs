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

    internal static ScriptException WrapError(this ScriptDocument script, string section, string key, string code, Exception error)
    {
        var detail = DiagnosticMessage.From(error) ?? new DiagnosticMessage("Diagnostic.ExternalError", "{0}", error.Message);
        return script.Error(section, key, detail, code, error);
    }
}
