namespace NanoInstaller.Studio.Tests;

internal sealed class LicenseFixture : IDisposable
{
    internal const string TEXT = "Test agreement\n{{Directory}} is literal.";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("nano-agreement-");

    internal LicenseFixture()
    {
        var path = Path.Combine(folder.FullName, "LICENSE");
        File.WriteAllText(path, TEXT);
        Defines = new() { ["License"] = path };
    }

    internal Dictionary<string, string> Defines { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        folder.Delete(true);
    }
}
