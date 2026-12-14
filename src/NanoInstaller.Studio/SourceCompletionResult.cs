namespace NanoInstaller.Studio;

internal sealed record SourceCompletionResult(string Source, int Caret, int Start, int End,
    IReadOnlyList<string> Items, int? ValueOffset = null);
