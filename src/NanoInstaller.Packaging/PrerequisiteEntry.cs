using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal sealed record PrerequisiteEntry(long Offset, PackageFile File);
