namespace NanoInstaller.Engine;

/// <summary>Identity and ownership on both sides of an installation transaction.</summary>
public sealed record InstallChange(
    string ProductId,
    string Directory,
    bool AllUsers,
    InstallRecord? Previous,
    InstallRecord? Next,
    bool Legacy,
    string[] Originals,
    string[] CreatedDirectories)
{
    public Core.PlanItem[] LegacyLinks { get; init; } = [];
    public string? LegacyId { get; init; }
}
