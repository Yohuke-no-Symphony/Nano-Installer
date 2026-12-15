namespace NanoInstaller.Engine;

internal sealed record EnvironmentVariableValue(string? Value, bool Expandable = false);
