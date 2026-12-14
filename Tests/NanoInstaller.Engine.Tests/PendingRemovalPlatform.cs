using System.Text.Json;

namespace NanoInstaller.Engine.Tests;

internal sealed class PendingRemovalPlatform(InstallChange expected) : IInstallationPlatform
{
    private readonly byte[] journal = JsonSerializer.SerializeToUtf8Bytes(expected, EngineJson.Default.InstallChange);
    internal bool Pending { get; private set; } = true;
    internal string? Location { get; init; }

    string? IInstallationPlatform.Find(string productId, bool allUsers) => Location;

    void IInstallationPlatform.Validate(string directory, bool allUsers)
    {
    }

    void IInstallationPlatform.ValidateRecovery(InstallChange change)
    {
        if (!Pending || !JsonSerializer.SerializeToUtf8Bytes(change, EngineJson.Default.InstallChange).SequenceEqual(journal))
        {
            throw new InvalidDataException("Recovery marker mismatch.");
        }
    }

    void IInstallationPlatform.Track(InstallChange change, bool active) => Pending = active;

    void IInstallationPlatform.Capture(InstallChange change, string workspace) => Assert.Fail();
    void IInstallationPlatform.Migrate(InstallChange change) => Assert.Fail();
    void IInstallationPlatform.Apply(InstallChange change) => Assert.Fail();
    void IInstallationPlatform.Restore(InstallChange change, string workspace) => Assert.Fail();
}
