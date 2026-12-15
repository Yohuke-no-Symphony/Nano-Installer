using NanoInstaller.Core;

namespace NanoInstaller.Packaging.Tests;

/// <summary>Checks executable resource replacement against real ICO directory entries.</summary>
public sealed class WindowsBrandingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("nano-icons-").FullName;
    private readonly InstallPlan plan = new() { Setup = { ["FileVersion"] = "1.0.0.0" } };

    /// <summary>Removes the synthetic executable and icon files.</summary>
    public void Dispose()
    {
        Directory.Delete(root, true);
    }

    /// <summary>A supplied icon replaces every language and name, preserving unrelated resources.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PreservesOtherResourcesAndReplacesIconsOnlyWhenRequested(bool replace)
    {
        var path = Path.Combine(root, "Setup.exe");
        TemplateImage.WriteBrandedTemplate(path);
        var before = TemplateImage.ReadResources(path);
        var icon = replace ? Path.Combine(AppContext.BaseDirectory, "NanoInstaller.ico") : null;
        WindowsBranding.Apply(path, plan, icon, "Setup");
        var after = TemplateImage.ReadResources(path);
        Assert.Equal("<assembly/>"u8.ToArray(), after.FindResource(1, 24, 0));
        Assert.Equal("Unrelated"u8.ToArray(), after.FindResource("Note", "Custom", 2052));
        Assert.NotEmpty(after.FindResource(1, 16, 0));
        if (icon != null)
        {
            TemplateImage.AssertIcon(path, icon);
        }
        else
        {
            var original = before.GetAllResources().ToArray();
            Assert.Equal(original.Length + 1, after.GetAllResources().Count());
            foreach (var (name, type, language, data) in original)
            {
                var match = Assert.Single(after.GetAllResources(), entry =>
                    entry.name.Equals(name) && entry.type.Equals(type) && entry.language == language);
                Assert.Equal(data, match.data);
            }
        }
    }

    /// <summary>Classic Windows bitmap entries remain supported alongside PNG entries.</summary>
    [Fact]
    public void ReadsBitmapFrames()
    {
        var path = Path.Combine(root, "Setup.exe");
        new TemplateImage().Write(path);
        var icon = Path.Combine(root, "Bitmap.ico");
        var bitmap = TemplateImage.BitmapFrame();
        File.WriteAllBytes(icon, [0, 0, 1, 0, 1, 0, 1, 1, 0, 0, 1, 0, 32, 0, (byte)bitmap.Length, 0, 0, 0,
            22, 0, 0, 0, .. bitmap]);
        WindowsBranding.Apply(path, plan, icon, "Setup");
        TemplateImage.AssertIcon(path, icon);
    }

    /// <summary>Verification checks both the directory and every referenced frame, including the last one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DetectsMismatchedResourceData(bool corruptGroup)
    {
        var path = Path.Combine(root, "Setup.exe");
        new TemplateImage().Write(path);
        var icon = Path.Combine(AppContext.BaseDirectory, "NanoInstaller.ico");
        WindowsBranding.Apply(path, plan, icon, "Setup");
        var expected = WindowsIcon.Read(icon);
        var resources = TemplateImage.ReadResources(path);
        if (corruptGroup)
        {
            resources.AddResource(32512, 14, 0, [0]);
        }
        else
        {
            resources.AddResource((ushort)expected.Frames.Length, 3, 0, expected.Frames[0]);
        }
        new TemplateImage(resources).Write(path);
        using var stream = File.OpenRead(path);
        var error = Assert.Throws<InvalidDataException>(() => PeIconResources.Verify(stream, expected));
        Assert.Equal("Diagnostic.IconVerification", DiagnosticMessage.From(error)?.Key);
    }

    /// <summary>Bad frame metadata, image data and truncated inputs fail before touching a template.</summary>
    [Theory]
    [InlineData("short-header")]
    [InlineData("short-directory")]
    [InlineData("directory-overlap")]
    [InlineData("truncated")]
    [InlineData("bad-format")]
    [InlineData("wrong-dimensions")]
    public void RejectsMalformedIcons(string invalid)
    {
        var path = Path.Combine(root, "Setup.exe");
        TemplateImage.WriteBrandedTemplate(path);
        var original = File.ReadAllBytes(path);
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "NanoInstaller.ico"));
        switch (invalid)
        {
            case "short-header":
                bytes = bytes[..4];
                break;
            case "short-directory":
                bytes = bytes[..16];
                break;
            case "directory-overlap":
                Array.Clear(bytes, 18, 4);
                break;
            case "truncated":
                bytes = bytes[..^1];
                break;
            case "bad-format":
                bytes[BitConverter.ToInt32(bytes, 18)] = 0;
                break;
            case "wrong-dimensions":
                bytes[6]++;
                break;
        }
        var icon = Path.Combine(root, "Broken.ico");
        File.WriteAllBytes(icon, bytes);
        Assert.Throws<InvalidDataException>(() => WindowsBranding.Apply(path, plan, icon, "Setup"));
        Assert.Equal(original, File.ReadAllBytes(path));
    }
}
