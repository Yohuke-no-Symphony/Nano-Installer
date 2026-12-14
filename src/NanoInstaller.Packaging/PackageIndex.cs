using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal sealed record PackageIndex(InstallPlan Plan, long RuntimeOffset, long PayloadOffset,
    long ApplicationEnd, long DataEnd, List<PackageFile> Runtime, List<PackageFile> Payload);
