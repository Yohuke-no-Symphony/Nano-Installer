using Microsoft.Win32;

namespace NanoInstaller.Platform.Windows;

internal sealed record RegistryEntry(string Path, string Name, string? Value, RegistryValueKind Kind = RegistryValueKind.String);
