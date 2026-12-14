using System.Text.Json.Serialization;

namespace NanoInstaller.Packaging;

[JsonSerializable(typeof(PackageIndex))]
[JsonSourceGenerationOptions(Converters = [typeof(StringMapConverter)], UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
internal partial class PackageJson : JsonSerializerContext
{
}
