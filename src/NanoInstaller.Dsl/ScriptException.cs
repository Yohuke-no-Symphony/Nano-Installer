using NanoInstaller.Core;

namespace NanoInstaller.Dsl;

/// <summary>Reports a project error at a one-based line and column.</summary>
public sealed class ScriptException(string code, int line, int column, string detail, Exception? inner = null)
    : Exception($"{line}:{column} [{code}] {detail}", inner)
{
    /// <summary>Preserves the structured diagnostic together with the original CLI detail.</summary>
    public ScriptException(string code, int line, int column, DiagnosticMessage diagnostic, Exception? inner = null)
        : this(code, line, column, diagnostic.Format(diagnostic.English), inner)
    {
        diagnostic.Attach(this);
    }

    public DiagnosticMessage? Diagnostic => DiagnosticMessage.From(this);
    public string Code { get; } = code;
    public int Line { get; } = line;
    public int Column { get; } = column;
    public string Detail { get; } = detail;
}
