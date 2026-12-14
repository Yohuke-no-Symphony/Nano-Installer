using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

/// <summary>Provides the compiled presentation and initial installation preferences.</summary>
public sealed record WizardRequest(InstallPlan Plan, WizardOptions Defaults, bool IsUpgrade = false, bool IsPreview = false,
    IReadOnlyDictionary<string, string>? Resources = null, string? BaseDirectory = null, long RequiredBytes = 0,
    Func<Stream>? OpenDefaultLogo = null, Func<WizardOptions, CancellationToken, Task>? Simulate = null,
    WizardEnvironment? Environment = null);
