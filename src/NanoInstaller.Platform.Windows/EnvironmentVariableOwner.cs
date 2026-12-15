using NanoInstaller.Engine;

namespace NanoInstaller.Platform.Windows;

internal sealed record EnvironmentVariableOwner(string Installed, EnvironmentVariableValue Original);
