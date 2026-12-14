namespace NanoInstaller.Engine;

/// <summary>Extracts a previously authenticated package to an empty staging directory.</summary>
public delegate void ExtractFiles(string directory, IProgress<long> progress, CancellationToken cancellationToken);
