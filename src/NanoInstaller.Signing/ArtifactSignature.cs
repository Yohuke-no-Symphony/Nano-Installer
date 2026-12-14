namespace NanoInstaller.Signing;

/// <summary>Portable release metadata and detached, fixed-width ECDSA signature.</summary>
public sealed record ArtifactSignature(int SchemaVersion, string Algorithm, string ProductId, string Tag,
    string Rid, string FileName, long Size, string Sha256, string Signature);
