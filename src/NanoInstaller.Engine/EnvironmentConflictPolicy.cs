namespace NanoInstaller.Engine;

/// <summary>Determines how this invocation handles a conflicting, unowned environment variable.</summary>
public enum EnvironmentConflictPolicy
{
    Keep,
    Overwrite,
    Fail,
    Ask
}
