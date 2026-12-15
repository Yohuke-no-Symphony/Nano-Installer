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
        plan.Computed.Add("Name", "if(Task.DesktopShortcut, 'desktop', 'menu')");
        plan.Uninstall["CleanupText.zh-CN"] = "删除应用数据";
        plan.UninstallActions.Add(new("Data", new()
        {
            ["Type"] = "RemoveDirectory", ["Root"] = "ProductAppData", ["Target"] = ".", ["Condition"] = "Uninstall.Cleanup"
        }));
        var index = new PackageIndex(plan, 1, 2, 3, 4, [], []);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(index, PackageJson.Default.PackageIndex);
        var copy = JsonSerializer.Deserialize(bytes, PackageJson.Default.PackageIndex)!.Plan;
        Assert.Equal(2, copy.SchemaVersion);
        Assert.Equal("Client", copy.Layout["root"]);
        Assert.Equal(plan.Computed["Name"], copy.Computed["name"]);
        Assert.Equal("删除应用数据", copy.Uninstall["cleanuptext.zh-cn"]);
        Assert.Equal("Uninstall.Cleanup", Assert.Single(copy.UninstallActions).Get("condition"));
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
        Assert.Empty(index.Plan.FileAssociations);
        Assert.Empty(index.Plan.UrlProtocols);
        Assert.Empty(index.Plan.Prerequisites);
    }

    /// <summary>The tool refuses incompatible protocols and same-version runtimes lacking the new DSL support.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RejectsOldRuntimeManifest(int protocol)
    {
        Assert.Equal(2, TemplateCatalog.PROTOCOL);
        var directory = Directory.CreateTempSubdirectory("NanoTemplateMeta");
        try
        {
            var json = JsonSerializer.Serialize(new
            {
                protocol,
                version = TemplateCatalog.VERSION,
                capabilities = new[] { "expressions", "uninstallActions" }
            });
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
