using System.Text.Json;
using NanoInstaller.Core;
using NanoInstaller.Packaging;

namespace NanoInstaller.Packaging.Tests;

/// <summary>Checks compatibility using metadata only, without producing a Windows installer.</summary>
public sealed class LayoutProtocolTests
{
    /// <summary>The AOT serializer must preserve layout styling and IDs with case-insensitive property lookup.</summary>
    [Fact]
    public void CompiledLayoutRoundTrips()
    {
        var plan = new InstallPlan { SchemaVersion = 2 };
        plan.Layout["Root"] = "Client";
        plan.Window["Title.zh-CN"] = "安装";
        plan.Styles.Add(new("Primary", new() { ["Foreground"] = "#000000" }));
        plan.Controls.Add(new("Forward", new() { ["Action"] = "Install", ["OnPage"] = "First" }));
        var index = new PackageIndex(plan, 1, 2, 3, 4, [], []);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(index, PackageJson.Default.PackageIndex);
        var copy = JsonSerializer.Deserialize(bytes, PackageJson.Default.PackageIndex)!.Plan;
        Assert.Equal(2, copy.SchemaVersion);
        Assert.Equal("Client", copy.Layout["root"]);
        Assert.Equal("安装", copy.Window["title.zh-cn"]);
        Assert.Equal("#000000", Assert.Single(copy.Styles).Get("foreground"));
        Assert.Equal("First", Assert.Single(copy.Controls).Get("OnPage"));
    }

    /// <summary>Legacy plans without the new presentation keys continue to deserialize with empty defaults.</summary>
    [Fact]
    public void LegacyPlanDefaultsToLayoutOne()
    {
        var index = JsonSerializer.Deserialize("""{"Plan":{"SchemaVersion":1}}""", PackageJson.Default.PackageIndex);
        Assert.Equal(1, index!.Plan.SchemaVersion);
        Assert.Empty(index.Plan.Layout);
        Assert.Empty(index.Plan.Styles);
    }

    /// <summary>The tool refuses templates that predate editable layouts before inspecting any executable.</summary>
    [Fact]
    public void RejectsOldRuntimeManifest()
    {
        Assert.Equal(2, TemplateCatalog.PROTOCOL);
        var directory = Directory.CreateTempSubdirectory("NanoTemplateMeta");
        try
        {
            var json = JsonSerializer.Serialize(new { protocol = 1, version = TemplateCatalog.VERSION });
            File.WriteAllText(Path.Combine(directory.FullName, "template.json"), json);
            var error = Assert.Throws<InvalidDataException>(() => TemplateCatalog.Validate(directory.FullName));
            Assert.Contains("Incompatible", error.Message);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
