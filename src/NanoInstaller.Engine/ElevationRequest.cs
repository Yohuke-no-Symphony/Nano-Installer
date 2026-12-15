using NanoInstaller.Core;

namespace NanoInstaller.Engine;

/// <summary>Transfers a machine installation or the identifier of one package-defined prerequisite.</summary>
public sealed record ElevationRequest(InstallOptions? Options, EnvironmentConflictPolicy OnConflict = EnvironmentConflictPolicy.Keep,
    string? PrerequisiteId = null)
{
    /// <summary>Rejects mixed operations and any request to elevate an undeclared installer.</summary>
    public void Validate(InstallPlan plan)
    {
        var valid = PrerequisiteId == null
            ? Options is { AllUsers: true } && Enum.IsDefined(OnConflict)
            : Options == null && OnConflict == EnvironmentConflictPolicy.Keep && PrerequisiteId.Length > 0 &&
                plan.Prerequisites.Count(item => item.Id == PrerequisiteId &&
                    bool.TryParse(item.Get("RequireAdmin"), out var admin) && admin) == 1;
        if (!valid)
        {
            throw new InvalidDataException("Invalid elevated installation request.");
        }
    }
}
