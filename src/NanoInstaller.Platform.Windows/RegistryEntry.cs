using System.Text.Json.Serialization;
using Microsoft.Win32;
using NanoInstaller.Engine;

namespace NanoInstaller.Platform.Windows;

internal sealed record RegistryEntry(string Path, string Name, string? Value, RegistryValueKind Kind = RegistryValueKind.String)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EnvironmentVariableChange[]? VariableChanges { get; init; }
}
