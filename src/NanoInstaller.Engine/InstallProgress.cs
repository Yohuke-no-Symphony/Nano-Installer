namespace NanoInstaller.Engine;

/// <summary>Fraction of the complete operation and a localizable phase name.</summary>
public sealed record InstallProgress(double Fraction, string Phase, string? Item = null);
