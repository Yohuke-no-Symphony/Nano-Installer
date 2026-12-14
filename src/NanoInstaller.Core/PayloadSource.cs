namespace NanoInstaller.Core;

/// <summary>Maps a local file into a package-relative destination.</summary>
public sealed record PayloadSource(string SourcePath, string TargetPath, string Component = "", string Condition = "");
