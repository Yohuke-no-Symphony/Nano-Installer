namespace NanoInstaller.Core;

/// <summary>Captures the raw choices supplied by the wizard, CLI or an earlier installation.</summary>
public sealed record SelectionInput(string Directory, bool AllUsers, bool DesktopShortcut, bool StartMenuShortcut,
    bool LaunchApplication, string Language, IReadOnlyList<string>? Components, IReadOnlyList<string>? Tasks,
    IReadOnlyDictionary<string, string>? Variables);
