using System.Text.Json.Serialization;

namespace NanoInstaller.Platform.Windows;

[JsonSerializable(typeof(RegistryEntry[]))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(Dictionary<string, EnvironmentVariableOwner>), TypeInfoPropertyName = "VariableOwners")]
internal partial class RegistryJson : JsonSerializerContext;
