using System.Security.Cryptography;
using NanoInstaller.Core;
using NanoInstaller.Signing;

namespace NanoInstaller.Packaging.Tests;

/// <summary>Validates an entire package including the untrusted filesystem boundary.</summary>
public sealed class PackageTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("nano-pack-").FullName;

    /// <summary>Removes all files created by the test.</summary>
    public void Dispose()
    {
        Directory.Delete(root, true);
    }

    /// <summary>A compressed file may span multiple independent blocks.</summary>
    [Fact]
    public void RoundTripAndDetectCorruption()
    {
        var path = Path.Combine(root, "fixture.bin");
        using (var stream = File.Create(path))
        {
            stream.SetLength(17 * 1024 * 1024);
        }
        var plan = new InstallPlan { Setup = { ["Id"] = "Example" } };
        var file = new PayloadSource(path, "data/示例.bin");
        using (var stream = File.Create(Path.Combine(root, "setup")))
        {
            WriteHeader(stream);
            PackageWriter.Write(stream, plan, [new(path, "wizard.exe")], [file], 1, default);
        }
        var package = Path.Combine(root, "setup");
        using (var reader = PackageReader.Open(package))
        {
            reader.Verify();
            var target = Path.Combine(root, "target");
            reader.ExtractPayload(target);
            Assert.Equal(new FileInfo(path).Length, new FileInfo(Path.Combine(target, file.TargetPath)).Length);
            Assert.False(File.Exists(Path.Combine(target, "wizard.exe")));
            Assert.Equal("Example", reader.Plan.Get("id"));
        }
        using (var stream = File.OpenWrite(package))
        {
            stream.Position = 512 + 12;
            stream.WriteByte(143);
        }
        Assert.ThrowsAny<InvalidDataException>(() =>
        {
            using var reader = PackageReader.Open(package);
            reader.Verify();
        });
    }

    /// <summary>An invalid filename must be refused even on non-Windows build hosts.</summary>
    [Theory]
    [InlineData("../bad")]
    [InlineData("C:/bad")]
    [InlineData("AUX.txt")]
    [InlineData("a/w. ")]
    [InlineData(@"\\host\share\x")]
    [InlineData("readme:stream")]
    public void RejectsUntrustedPath(string path)
    {
        Assert.Throws<InvalidDataException>(() => PackagePaths.Validate(path));
    }

    /// <summary>Signatures authenticate both bytes and release identity.</summary>
    [Fact]
    public void DetachedSignatureBindsMetadata()
    {
        var file = Path.Combine(root, "build.exe");
        File.WriteAllText(file, "release");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signature = ArtifactSigner.Sign(file, "Example", "rel/beta/1.0.0.2", "win-x64", key);
        Assert.True(ArtifactSigner.Verify(file, signature, key));
        Assert.False(ArtifactSigner.Verify(file, signature, other));
        Assert.False(ArtifactSigner.Verify(file, signature with { Tag = "rel/stable/1.0.0.1" }, key));
        File.AppendAllText(file, "!");
        Assert.False(ArtifactSigner.Verify(file, signature, key));
    }

    /// <summary>Certificate table offsets locate the same package and invalid ranges fail closed.</summary>
    [Fact]
    public void SeparatesInstallerCostAndLocatesSignedOverlay()
    {
        var path = Path.Combine(root, "fixture.exe");
        var data = Path.Combine(root, "sample");
        File.WriteAllText(data, "content");
        using (var stream = File.Create(path))
        {
            WriteHeader(stream);
            PackageWriter.Write(stream, new(), [new(data, "wizard.exe")],
                [new(data, "product.exe"), new(data, "Uninstall.exe")], 5, default);
        }
        long overhead;
        using (var package = PackageReader.Open(path))
        {
            package.Verify();
            overhead = package.OverheadBytes;
            Assert.True(package.UninstallerBytes > 0);
            Assert.Equal(package.PayloadBytes, package.UninstallerBytes);
            Assert.Equal(new FileInfo(path).Length, overhead + package.PayloadBytes);
        }
        using (var stream = File.OpenWrite(path))
        {
            using var writer = new BinaryWriter(stream);
            stream.Position = 128 + 24 + 112 + 32;
            writer.Write((uint)stream.Length);
            writer.Write(16u);
            stream.Position = stream.Length;
            writer.Write(new byte[16]);
        }
        using (var package = PackageReader.Open(path))
        {
            package.Verify();
            Assert.Equal(overhead + 16, package.OverheadBytes);
        }
        using (var stream = File.OpenWrite(path))
        {
            stream.SetLength(stream.Length - 1);
        }
        Assert.Throws<InvalidDataException>(() => PackageReader.Open(path));
        Assert.Throws<InvalidDataException>(() => PackagePaths.CheckEntries(["Foo.exe", "foo.EXE"]));
        Assert.Throws<InvalidDataException>(() => PackagePaths.CheckEntries(["folder", "folder/app"]));
    }

    private static void WriteHeader(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        writer.Write((ushort)0x5a4d);
        stream.Position = 60;
        writer.Write(128);
        stream.Position = 128;
        writer.Write(0x4550);
        writer.Write((ushort)0x8664);
        stream.Position = 128 + 24;
        writer.Write((ushort)0x20b);
        stream.Position = 512;
    }

    /// <summary>PE branding and the inventory are portable and do not require a Windows resource API.</summary>
    [Fact]
    public void RewritesPeResourcesWithoutMutatingTheTemplate()
    {
        var files = new Dictionary<string, string>();
        var template = Directory.CreateDirectory(Path.Combine(root, "template")).FullName;
        Directory.CreateDirectory(Path.Combine(template, "runtime"));
        foreach (var name in new[] { "Bootstrap.exe", "Uninstall.exe", "runtime/NanoInstaller.Setup.exe" })
        {
            var path = Path.Combine(template, name);
            TemplateImage.WriteBrandedTemplate(path);
            files.Add(name, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
        }
        File.WriteAllText(Path.Combine(template, "template.json"), System.Text.Json.JsonSerializer.Serialize(new
        {
            version = TemplateCatalog.VERSION,
            protocol = TemplateCatalog.PROTOCOL,
            capabilities = new[] { "expressions", "uninstallActions", "windowsIntegration", "licenseFiles", "environmentVariables", "urlProtocols", "prerequisites" },
            files
        }));
        var app = Path.Combine(root, "App.exe");
        File.WriteAllText(app, "test");
        var plan = new InstallPlan
        {
            Setup =
            {
                ["Id"] = "Example",
                ["Name"] = "示例",
                ["Version"] = "1.2.3",
                ["Tag"] = "v1.2.3",
                ["Architecture"] = "win-x64",
                ["FileVersion"] = "1.2.3.4"
            },
            Output = { ["FileName"] = "Example-Setup.exe" }
        };
        var icon = Path.Combine(AppContext.BaseDirectory, "NanoInstaller.ico");
        plan.Prerequisites.Add(new("Runtime", new() { ["Source"] = "0000.exe" }));
        var input = new BuildInput(plan, [new(app, "App.exe")], icon)
        {
            Prerequisites = [new(app, "0000.exe")]
        };
        var setup = PackageBuilder.Build(input, root, template);
        TemplateCatalog.Validate(template);
        using var package = PackageReader.Open(setup);
        package.Verify();
        Assert.Equal("0000.exe", Assert.Single(package.Prerequisites).Path);
        Assert.DoesNotContain(package.Files, file => file.Path == "0000.exe");
        var output = Path.Combine(root, "installed");
        package.ExtractPayload(output);
        var runtime = Path.Combine(root, "runtime");
        package.ExtractRuntime(runtime);
        foreach (var exe in new[] { setup, Path.Combine(output, "Uninstall.exe"), Path.Combine(runtime, TemplateCatalog.SETUP) })
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal("1.2.3.4", info.FileVersion);
                Assert.Equal("示例", info.ProductName);
            }
            var image = File.ReadAllBytes(exe);
            Assert.True(image.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes("示例")) >= 0);
            TemplateImage.AssertIcon(exe, icon);
        }
        Assert.Throws<IOException>(() => PackageBuilder.Build(input, root, template));
        File.AppendAllText(Path.Combine(template, "Uninstall.exe"), "changed");
        Assert.Throws<InvalidDataException>(() => TemplateCatalog.Validate(template));
    }

    /// <summary>The cross-platform verification vector contains a public key only.</summary>
    [Fact]
    public void VerifiesPublishedVectorAndRejectsSubstitution()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Vectors", "release.dat");
        using var key = ArtifactSigner.LoadKey(Path.Combine(AppContext.BaseDirectory, "Vectors", "verify.pub"));
        var signature = ArtifactSigner.Read(file + ".sig.json");
        Assert.True(ArtifactSigner.Verify(file, signature, key));
        Assert.False(ArtifactSigner.Verify(file, signature with { Rid = "osx-arm64" }, key));
        Assert.False(ArtifactSigner.Verify(file, signature with { Size = 0 }, key));
        Assert.False(ArtifactSigner.Verify(file, signature with { SchemaVersion = 2 }, key));
        Assert.False(ArtifactSigner.Verify(file, signature with { Sha256 = new string('0', 64) }, key));
        Assert.Throws<CryptographicException>(() => ArtifactSigner.Sign(file, "id", "v2", "win-x64", key));
    }
}
