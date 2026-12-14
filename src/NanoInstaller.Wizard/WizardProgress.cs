namespace NanoInstaller.Wizard;

/// <summary>Reports a fraction from zero to one and the current operation.</summary>
public sealed record WizardProgress(double Fraction, string Status);
