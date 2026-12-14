using System.Text.Json.Serialization;

namespace NanoInstaller.Signing;

[JsonSerializable(typeof(ArtifactSignature))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = true)]
internal partial class SignatureJson : JsonSerializerContext
{
}
