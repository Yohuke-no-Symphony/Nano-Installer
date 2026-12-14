namespace NanoInstaller.Wizard;

/// <summary>Describes a confirmed installation and its selected features.</summary>
public sealed record WizardOptions(string Directory, bool AllUsers, bool DesktopShortcut, bool LaunchApplication,
    bool StartMenuShortcut = true, IReadOnlyList<string>? Components = null, IReadOnlyList<string>? Tasks = null,
    IReadOnlyDictionary<string, string>? Variables = null, string? Language = null);
