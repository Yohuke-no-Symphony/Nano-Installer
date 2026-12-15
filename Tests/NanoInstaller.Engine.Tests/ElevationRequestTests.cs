using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Engine.Tests;

/// <summary>Constrains elevated operations to a package item ID or a machine installation.</summary>
public sealed class ElevationRequestTests
{
    private readonly InstallPlan plan = new()
    {
        Prerequisites =
        [
            new("Runtime", new() { ["Source"] = "0000.exe", ["RequireAdmin"] = "true" }),
            new("Local", new() { ["Source"] = "0001.msi" })
        ]
    };

    /// <summary>The selected policy is transient and the wire format contains no executable path or arguments.</summary>
    [Fact]
    public void TypedRequestsRoundTrip()
    {
        var request = new ElevationRequest(new("Demo", true, false), EnvironmentConflictPolicy.Overwrite);
        var json = JsonSerializer.Serialize(request, EngineJson.Default.ElevationRequest);
        var copy = JsonSerializer.Deserialize(json, EngineJson.Default.ElevationRequest)!;
        Assert.Equal(request, copy);
        copy.Validate(plan);
        var dependency = new ElevationRequest(null, PrerequisiteId: "Runtime");
        dependency.Validate(plan);
        var text = JsonSerializer.Serialize(dependency, EngineJson.Default.ElevationRequest);
        Assert.DoesNotContain("0000.exe", text);
        Assert.DoesNotContain("Arguments", text);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(
            """{"PrerequisiteId":"Runtime","Arguments":"unexpected"}""", EngineJson.Default.ElevationRequest));
    }

    /// <summary>Unexpected policies, mixed operations and undeclared privileged items are rejected.</summary>
    [Fact]
    public void RejectsUntrustedSelections()
    {
        var options = new InstallOptions("Demo", true, false);
        ElevationRequest[] invalid =
        [
            new(null), new(null, PrerequisiteId: "Unknown"), new(null, PrerequisiteId: "Local"),
            new(null, EnvironmentConflictPolicy.Overwrite, "Runtime"), new(options, PrerequisiteId: "Runtime"),
            new(options with { AllUsers = false }), new(options, (EnvironmentConflictPolicy)42)
        ];
        foreach (var request in invalid)
        {
            Assert.Throws<InvalidDataException>(() => request.Validate(plan));
        }
    }
}
