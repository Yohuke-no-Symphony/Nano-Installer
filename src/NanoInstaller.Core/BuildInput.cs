namespace NanoInstaller.Core;

/// <summary>Resolved file sources and the corresponding installation plan.</summary>
public sealed record BuildInput(InstallPlan Plan, List<PayloadSource> Files, string? IconPath = null)
{
    public List<PayloadSource> Prerequisites { get; init; } = [];
    public List<PayloadSource> Resources { get; init; } = [];
}
