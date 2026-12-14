namespace NanoInstaller.Engine;

/// <summary>Choices supplied by the interactive wizard or silent installation.</summary>
public sealed record InstallOptions(
    string Directory,
    bool AllUsers,
    bool DesktopShortcut,
    bool StartMenuShortcut = true,
    string[]? Components = null,
    string[]? Tasks = null,
    Dictionary<string, string>? Variables = null,
    string? Language = null,
    bool LaunchApplication = false)
{
    public string Scope => AllUsers ? "AllUsers" : "CurrentUser";
}
