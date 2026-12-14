using System.Text.Json.Serialization;

namespace NanoInstaller.Platform.Windows;

[JsonSerializable(typeof(RegistryEntry[]))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class RegistryJson : JsonSerializerContext;
