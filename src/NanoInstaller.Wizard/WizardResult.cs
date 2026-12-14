namespace NanoInstaller.Wizard;

/// <summary>Returns the outcome of an installation transaction.</summary>
public sealed record WizardResult(bool Success, string? Message = null);
