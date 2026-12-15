using System.Text.Json.Serialization;

namespace NanoInstaller.Engine;

/// <summary>Source-generated transaction and elevation metadata for Native AOT.</summary>
[JsonSerializable(typeof(InstallRecord))]
[JsonSerializable(typeof(InstallChange))]
[JsonSerializable(typeof(InstallOptions))]
[JsonSerializable(typeof(ElevationRequest))]
[JsonSourceGenerationOptions(IgnoreReadOnlyProperties = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = [typeof(Packaging.StringMapConverter)])]
public partial class EngineJson : JsonSerializerContext;
