using System.Security.Cryptography;
using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging.Tests;

/// <summary>Checks the separately compressed and verified prerequisite inventory.</summary>
public sealed class PrerequisitePackageTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("nano-prerequisites-").FullName;

    /// <summary>Removes package fixtures and extracted files.</summary>
    public void Dispose()
    {
        Directory.Delete(root, true);
    }

    /// <summary>Only the selected installer reaches its staging folder. No prerequisite reaches the product.</summary>
    [Fact]
    public void SeparateSectionsRoundTripInDeclarationOrder()
    {
        var path = WritePackage();
        using var package = PackageReader.Open(path);
        package.Verify();
        Assert.True(package.PrerequisiteBytes > 0);
        Assert.Equal(new[] { "0000.exe", "0001.msi" }, package.Prerequisites.Select(item => item.Path));
        Assert.Equal(new[] { "Runtime", "Database" }, package.Plan.Prerequisites.Select(item => item.Id));
        Assert.Equal("App.exe", Assert.Single(package.Files).Path);
        var runtime = Path.Combine(root, "runtime");
        var payload = Path.Combine(root, "app");
        var all = Path.Combine(root, "all");
        var selected = Path.Combine(root, "selected");
        package.ExtractRuntime(runtime);
        package.ExtractPayload(payload);
        package.ExtractPrerequisites(all);
        package.ExtractPrerequisite("Database", selected);
        Assert.Equal("wizard.exe", Path.GetFileName(Assert.Single(Directory.GetFiles(runtime))));
        Assert.Equal("App.exe", Path.GetFileName(Assert.Single(Directory.GetFiles(payload))));
        Assert.Equal("First installer", File.ReadAllText(Path.Combine(all, "0000.exe")));
        Assert.Equal("Second installer", File.ReadAllText(Path.Combine(all, "0001.msi")));
        Assert.Equal("Second installer", File.ReadAllText(Assert.Single(Directory.GetFiles(selected))));
        Assert.Throws<IOException>(() => package.ExtractPrerequisite("Runtime", selected));
        Assert.Throws<InvalidDataException>(() => package.ExtractPrerequisite("Unknown", Path.Combine(root, "none")));
        Assert.False(Directory.Exists(Path.Combine(root, "none")));
    }

    /// <summary>Changes to the public plan cannot redirect or amend executable declarations.</summary>
    [Fact]
    public void ExecutableDeclarationsAreIsolatedFromEditablePlan()
    {
        using var package = PackageReader.Open(WritePackage());
        package.Plan.Prerequisites[0].Values["Arguments"] = "--changed";
        package.Plan.Prerequisites.Clear();
        var copy = package.ReadPrerequisitePlan();
        Assert.Equal("--silent", copy[0].Get("Arguments"));
        copy[0].Values["Arguments"] = "--changed-again";
        Assert.Equal("--silent", package.ReadPrerequisitePlan()[0].Get("Arguments"));
        package.ExtractPrerequisite("Runtime", Path.Combine(root, "test"));
    }

    /// <summary>Older package indexes have no dependency section or prerequisite declarations.</summary>
    [Fact]
    public void ReadsPackagesWithoutPrerequisiteMetadata()
    {
        var path = Path.Combine(root, "legacy.exe");
        new TemplateImage().Write(path);
        using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write))
        {
            var start = stream.Position;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Plan = new
                {
                    SchemaVersion = 1,
                    Computed = new Dictionary<string, string>(),
                    Uninstall = new Dictionary<string, string>(),
                    UninstallActions = Array.Empty<PlanItem>()
                },
                RuntimeOffset = start,
                PayloadOffset = start,
                ApplicationEnd = start,
                DataEnd = start,
                Runtime = Array.Empty<PackageFile>(),
                Payload = Array.Empty<PackageFile>()
            });
            WriteIndex(stream, bytes);
        }
        using var package = PackageReader.Open(path);
        package.Verify();
        Assert.Equal(0, package.PrerequisiteBytes);
        Assert.Empty(package.Prerequisites);
        Assert.Empty(package.Plan.Prerequisites);
        Assert.Empty(package.Plan.FileAssociations);
        Assert.Empty(package.Plan.UrlProtocols);
    }

    /// <summary>Invalid metadata cannot replace a declared installer, even with a recomputed index checksum.</summary>
    [Theory]
    [InlineData("unknown-source")]
    [InlineData("duplicate-id")]
    [InlineData("injected-file")]
    [InlineData("nested")]
    [InlineData("overlap")]
    [InlineData("wrong-type")]
    [InlineData("null-section")]
    [InlineData("null-declarations")]
    [InlineData("null-protocols")]
    public void RejectsMismatchedInventory(string mutation)
    {
        var path = WritePackage();
        RewriteIndex(path, index =>
        {
            var first = index.Prerequisites[0];
            var plan = index.Plan.Prerequisites;
            switch (mutation)
            {
                case "unknown-source":
                    plan[0].Values["Source"] = "elsewhere.exe";
                    break;
                case "duplicate-id":
                    plan[0] = plan[0] with { Id = "DATABASE" };
                    break;
                case "injected-file":
                    plan.RemoveAt(0);
                    break;
                case "nested":
                case "wrong-type":
                    var target = mutation == "nested" ? "folder/source.exe" : "source.cmd";
                    plan[0].Values["Source"] = target;
                    index.Prerequisites[0] = first with { File = first.File with { Path = target } };
                    break;
                case "overlap":
                    index.Prerequisites[0] = first with { Offset = index.Prerequisites[1].Offset };
                    break;
                case "null-section":
                    index.Prerequisites = null!;
                    break;
                case "null-declarations":
                    index.Plan.Prerequisites = null!;
                    break;
                case "null-protocols":
                    index.Plan.UrlProtocols = null!;
                    break;
            }
        });
        Assert.Throws<InvalidDataException>(() => PackageReader.Open(path));
    }

    /// <summary>The selected file and full package are independently checked against the embedded digest.</summary>
    [Fact]
    public void VerifiesEachInstallerBeforeReturning()
    {
        var path = WritePackage();
        RewriteIndex(path, index =>
        {
            var first = index.Prerequisites[0];
            index.Prerequisites[0] = first with { File = first.File with { Sha256 = new('0', 64) } };
        });
        using var package = PackageReader.Open(path);
        Assert.Throws<InvalidDataException>(() => package.Verify());
        Assert.Throws<InvalidDataException>(() => package.ExtractPrerequisite("Runtime", Path.Combine(root, "first")));
        package.ExtractPrerequisite("Database", Path.Combine(root, "second"));
        Assert.Throws<OperationCanceledException>(() => package.ExtractPrerequisite("Database", Path.Combine(root, "third"), new(true)));
    }

    private string WritePackage()
    {
        var source = Path.Combine(root, "source");
        var first = Path.Combine(root, "first.exe");
        var second = Path.Combine(root, "second.msi");
        File.WriteAllText(source, "Packaged data");
        File.WriteAllText(first, "First installer");
        File.WriteAllText(second, "Second installer");
        var plan = new InstallPlan
        {
            Prerequisites =
            [
                new("Runtime", new() { ["Source"] = "0000.exe", ["Arguments"] = "--silent" }),
                new("Database", new() { ["Source"] = "0001.msi", ["RequireAdmin"] = "true" })
            ]
        };
        var path = Path.Combine(root, "setup.exe");
        new TemplateImage().Write(path);
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write);
        PackageWriter.Write(stream, plan, [new(source, "wizard.exe")], [new(source, "App.exe")], 1, default,
            [new(first, "0000.exe"), new(second, "0001.msi")]);
        return path;
    }

    private static void RewriteIndex(string path, Action<PackageIndex> change)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite);
        using var reader = new BinaryReader(stream);
        stream.Position = stream.Length - 16;
        var length = (int)reader.ReadInt64();
        var start = stream.Length - 48 - length;
        stream.Position = start;
        var index = JsonSerializer.Deserialize(reader.ReadBytes(length), PackageJson.Default.PackageIndex)!;
        change(index);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(index, PackageJson.Default.PackageIndex);
        stream.Position = start;
        WriteIndex(stream, bytes);
    }

    private static void WriteIndex(FileStream stream, byte[] bytes)
    {
        using var writer = new BinaryWriter(stream);
        writer.Write(bytes);
        writer.Write(SHA256.HashData(bytes));
        writer.Write((long)bytes.Length);
        writer.Write("NANOPK01"u8);
        stream.SetLength(stream.Position);
    }
}
