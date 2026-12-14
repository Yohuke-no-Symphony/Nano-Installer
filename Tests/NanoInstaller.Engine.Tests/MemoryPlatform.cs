using NanoInstaller.Engine;

namespace NanoInstaller.Engine.Tests;

internal sealed class MemoryPlatform : IInstallationPlatform
{
    internal string? Location { get; set; }
    internal bool FailRestore { get; set; }
    internal bool FailApply { get; set; }
    internal Action? BeforeApply { get; set; }
    internal int Restores { get; private set; }

    public string? Find(string productId, bool allUsers) => allUsers ? null : Location;

    public void Validate(string directory, bool allUsers) { }

    public void Capture(InstallChange change, string workspace)
    {
        File.WriteAllText(Path.Combine(workspace, "registry"), Location ?? "");
    }

    public void Migrate(InstallChange change)
    {
        File.Delete(Path.Combine(change.Directory, "obsolete.exe"));
        File.Delete(Path.Combine(change.Directory, "App.exe"));
        File.Delete(Path.Combine(change.Directory, "install-state.ini"));
        File.Delete(Path.Combine(change.Directory, "Uninstall.exe"));
        Location = null;
    }

    public void Apply(InstallChange change)
    {
        Location = change.Next?.Directory;
        BeforeApply?.Invoke();
        if (FailApply)
        {
            throw new IOException("Registration failed.");
        }
    }

    public void Restore(InstallChange change, string workspace)
    {
        if (FailRestore)
        {
            throw new IOException("Registration recovery interrupted.");
        }
        var old = File.ReadAllText(Path.Combine(workspace, "registry"));
        Location = old.Length == 0 ? null : old;
        Restores++;
    }
}
