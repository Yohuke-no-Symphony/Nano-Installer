using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Signing;

/// <summary>Authenticates a complete release artifact against a separately provisioned key.</summary>
public static class ArtifactSigner
{
    private const string ALG = "ES256";
    private const DSASignatureFormat FORMAT = DSASignatureFormat.IeeeP1363FixedFieldConcatenation;

    /// <summary>Creates a detached signature after platform signing has finished.</summary>
    public static ArtifactSignature Sign(string file, string productId, string tag, string rid, ECDsa privateKey)
    {
        CheckKey(privateKey);
        using var stream = File.OpenRead(file);
        var metadata = new ArtifactSignature(1, ALG, productId, tag, rid, Path.GetFileName(file),
            stream.Length, Convert.ToHexStringLower(SHA256.HashData(stream)), "");
        var signature = privateKey.SignData(Message(metadata), HashAlgorithmName.SHA256, FORMAT);
        return metadata with { Signature = Convert.ToBase64String(signature) };
    }

    /// <summary>Checks signed identity, actual filename, length and SHA-256 using a trusted public key.</summary>
    public static bool Verify(string file, ArtifactSignature info, ECDsa publicKey)
    {
        CheckKey(publicKey);
        Span<byte> signature = stackalloc byte[64];
        if (info.SchemaVersion != 1 || info.Algorithm != ALG || info.FileName != Path.GetFileName(file) ||
            info.Signature?.Length != 88 || !Convert.TryFromBase64String(info.Signature, signature, out var length) ||
            length != 64 || !publicKey.VerifyData(Message(info), signature, HashAlgorithmName.SHA256, FORMAT))
        {
            return false;
        }
        using var stream = File.OpenRead(file);
        return stream.Length == info.Size && Convert.ToHexStringLower(SHA256.HashData(stream)) == info.Sha256;
    }

    /// <summary>Loads a P-256 public key or unencrypted private key from a local PEM file.</summary>
    public static ECDsa LoadKey(string path)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(File.ReadAllText(path));
            CheckKey(key);
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>Reads versioned metadata with strict field names and a bounded record size.</summary>
    public static ArtifactSignature Read(string path)
    {
        if (new FileInfo(path).Length > 16384)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.SignatureSize", "Signature metadata is too large.");
        }
        return JsonSerializer.Deserialize(File.ReadAllBytes(path), SignatureJson.Default.ArtifactSignature)
            ?? throw DiagnosticMessage.InvalidData("Diagnostic.EmptySignature", "Empty signature metadata.");
    }

    /// <summary>Persists a sidecar without replacing an existing release file.</summary>
    public static void Write(string path, ArtifactSignature signature)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(signature, SignatureJson.Default.ArtifactSignature);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        output.Write(bytes);
    }

    private static void CheckKey(ECDsa key)
    {
        if (key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
        {
            throw new DiagnosticMessage("Diagnostic.KeyCurve", "Expected a NIST P-256 key.")
                .CreateException(text => new CryptographicException(text));
        }
    }

    private static byte[] Message(ArtifactSignature info)
    {
        string[] fields = ["NanoInstaller/1", info.Algorithm, info.ProductId, info.Tag, info.Rid,
            info.FileName, info.Size.ToString(CultureInfo.InvariantCulture), info.Sha256];
        if (fields.Any(value => string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl)))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.SigningFields", "Invalid signing fields.");
        }
        return Encoding.UTF8.GetBytes(string.Join('\n', fields) + "\n");
    }
}
