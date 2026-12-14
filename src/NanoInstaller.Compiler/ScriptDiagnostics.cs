using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal static class ScriptDiagnostics
{
    internal static ScriptException Error(this ScriptDocument script, string section, string? key, string detail,
        string code = "NS200", Exception? inner = null)
    {
        var line = script.Find(section, key) ?? script.Find(section);
        var context = key is null ? $"[{section}]" : $"[{section}] {key}";
        return new(code, line?.Line ?? 1, line is { ValueColumn: > 0 } ? line.ValueColumn : line?.Column ?? 1,
            $"{context}: {detail}", inner);
    }
}
