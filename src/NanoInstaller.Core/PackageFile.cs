namespace NanoInstaller.Core;

/// <summary>Inventory record independent of the build machine.</summary>
public sealed record PackageFile(string Path, long Size, string Sha256, string Component = "", string Condition = "");
