namespace NanoInstaller.Dsl;

/// <summary>Reports a project error at a one-based line and column.</summary>
public sealed class ScriptException(string code, int line, int column, string detail, Exception? inner = null)
    : Exception($"{line}:{column} [{code}] {detail}", inner)
{
    public string Code { get; } = code;
    public int Line { get; } = line;
    public int Column { get; } = column;
    public string Detail { get; } = detail;
}
