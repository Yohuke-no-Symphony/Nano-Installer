using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal sealed record PackageIndex(InstallPlan Plan, long RuntimeOffset, long PayloadOffset,
    long ApplicationEnd, long DataEnd, List<PackageFile> Runtime, List<PackageFile> Payload)
{
    public List<PrerequisiteEntry> Prerequisites { get; set; } = [];
    internal long RuntimeEnd => Prerequisites.Count == 0 ? PayloadOffset : Prerequisites[0].Offset;

    internal long PrerequisiteEnd(int position) =>
        position + 1 == Prerequisites.Count ? PayloadOffset : Prerequisites[position + 1].Offset;

    internal void ValidatePrerequisites()
    {
        if (Prerequisites == null || Plan.Prerequisites == null || Plan.Prerequisites.Count != Prerequisites.Count)
        {
            throw InvalidInventory();
        }
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var previous = RuntimeOffset;
        for (var position = 0; position < Prerequisites.Count; position++)
        {
            var entry = Prerequisites[position];
            var item = Plan.Prerequisites[position];
            if (entry?.File is not { Size: > 0, Sha256.Length: 64, Path: not null, Component: "", Condition: "" } file ||
                entry.Offset < previous || entry.Offset > PayloadOffset - 8 ||
                item?.Values == null || string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) ||
                file.Path.Contains('/') || file.Path != item.Get("Source"))
            {
                throw InvalidInventory();
            }
            PrerequisiteRules.Validate(item);
            previous = entry.Offset + 8;
        }
        PackagePaths.CheckEntries(Prerequisites.Select(entry => entry.File.Path));

        static InvalidDataException InvalidInventory() =>
            DiagnosticMessage.InvalidData("Diagnostic.Inventory", "Invalid inventory.");
    }
}
