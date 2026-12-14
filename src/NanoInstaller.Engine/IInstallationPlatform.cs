namespace NanoInstaller.Engine;

/// <summary>System registration and legacy integration boundary for transactional installs.</summary>
public interface IInstallationPlatform
{
    /// <summary>Resolves an existing product in one registry scope.</summary>
    string? Find(string productId, bool allUsers);

    /// <summary>Checks permissions and scope-specific directory policy.</summary>
    void Validate(string directory, bool allUsers);

    /// <summary>Marks an active durable transaction for discovery after interruption.</summary>
    void Track(InstallChange change, bool active)
    {
    }

    /// <summary>Verifies the interrupted transaction against state outside the installation directory.</summary>
    void ValidateRecovery(InstallChange change)
    {
    }

    /// <summary>Saves system changes to a durable rollback workspace.</summary>
    void Capture(InstallChange change, string workspace);

    /// <summary>Removes the verified legacy installation in its original scope.</summary>
    void Migrate(InstallChange change);

    /// <summary>Applies the requested product and system registrations.</summary>
    void Apply(InstallChange change);

    /// <summary>Restores system registrations captured before a failed transaction.</summary>
    void Restore(InstallChange change, string workspace);
}
