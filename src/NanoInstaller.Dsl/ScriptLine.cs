namespace NanoInstaller.Dsl;

/// <summary>Represents a source line including its original spelling, comment and line ending.</summary>
public sealed record ScriptLine(string Text, string Ending, int Line, int Column, string Section,
    string? Key = null, string? Value = null, int ValueColumn = 0, int ValueLength = 0, string Comment = "")
{
    public bool IsHeader => Key is null && Text.TrimStart().StartsWith('[');
}
