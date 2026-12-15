using System.Globalization;
using NanoInstaller.Core;
using NanoInstaller.Signing;

namespace NanoInstaller.Packaging;

/// <summary>Produces a self-extracting Windows setup using locally provisioned templates.</summary>
public static class PackageBuilder
{
    /// <summary>Builds and verifies an installer before publishing it into the output directory.</summary>
    public static string Build(BuildInput input, string outputDirectory, string? templateDirectory = null,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        return BuildCore(input, outputDirectory, templateDirectory,
            progress is null ? null : message => progress.Report(message.English), cancellationToken);
    }

    /// <summary>Builds and verifies an installer, reporting localizable progress events to a graphical host.</summary>
    public static string BuildWithDiagnostics(BuildInput input, string outputDirectory, string? templateDirectory = null,
        IProgress<DiagnosticMessage>? progress = null, CancellationToken cancellationToken = default)
    {
        return BuildCore(input, outputDirectory, templateDirectory, progress is null ? null : progress.Report, cancellationToken);
    }

    private static string BuildCore(BuildInput input, string outputDirectory, string? templateDirectory,
        Action<DiagnosticMessage>? report, CancellationToken cancellationToken)
    {
        var plan = input.Plan;
        var fileName = WindowsPath.Relative(plan.Output["FileName"]);
        if (fileName.Contains('/') || !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.SetupFilename", "Expected a setup filename.");
        }
        var level = int.Parse(plan.Output.GetValueOrDefault("CompressionLevel", "5"), CultureInfo.InvariantCulture);
        if (level is < 0 or > 9)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.CompressionLevel", "Expected compression level 0–9.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        templateDirectory ??= TemplateCatalog.DefaultDirectory;
        report?.Invoke(new("Build.CheckTemplate", "Checking Windows template"));
        TemplateCatalog.Validate(templateDirectory);
        var output = Path.GetFullPath(outputDirectory);
        var final = Path.Combine(output, fileName);
        if (File.Exists(final) || File.Exists(final + ".sig.json"))
        {
            throw new DiagnosticMessage("Diagnostic.DestinationExists", "Destination already exists: {0}", final)
                .CreateException(text => new IOException(text));
        }
        var thumb = Setting("Thumbprint", "NANO_SIGN_THUMBPRINT");
        var timestamp = Setting("TimestampUrl", "NANO_TIMESTAMP_URL");
        var keyName = plan.Signing.GetValueOrDefault("KeyEnvironment", "");
        var keyPath = Environment.GetEnvironmentVariable(keyName.Length > 0 ? keyName : "NANO_SIGN_KEY");
        if (keyName.Length > 0 && string.IsNullOrWhiteSpace(keyPath))
        {
            throw DiagnosticMessage.InvalidData(
                "Diagnostic.MissingSigningVariable", "Missing signing environment variable {0}.", keyName);
        }
        if (thumb.Length == 0 != (timestamp.Length == 0))
        {
            throw DiagnosticMessage.InvalidData(
                "Diagnostic.SigningOptions", "Signing requires both a certificate thumbprint and a timestamp URL.");
        }
        if (keyPath != null && (string.IsNullOrWhiteSpace(plan.Get("Tag")) ||
            input.Files.Concat(input.Resources).Concat(input.Prerequisites).Any(f => string.Equals(Path.GetFullPath(f.SourcePath),
                Path.GetFullPath(keyPath), StringComparison.OrdinalIgnoreCase))))
        {
            throw DiagnosticMessage.InvalidData(
                "Diagnostic.SigningKeyLocation", "Provide a release tag and keep the signing key outside all packaged directories.");
        }
        using var key = keyPath == null ? null : ArtifactSigner.LoadKey(keyPath);
        Directory.CreateDirectory(output);
        var stage = Directory.CreateDirectory(Path.Combine(output, ".nano-build-" + Guid.NewGuid().ToString("N")));
        try
        {
            var setup = Copy("Bootstrap.exe", fileName);
            var uninstaller = Copy("Uninstall.exe", "Uninstall.exe");
            report?.Invoke(new("Build.WriteResources", "Writing product resources"));
            WindowsBranding.Apply(setup, plan, input.IconPath, plan.Get("Name") + " Setup");
            WindowsBranding.Apply(uninstaller, plan, input.IconPath, plan.Get("Name") + " Uninstall");
            var runtime = TemplateCatalog.Sources(Path.Combine(templateDirectory, "runtime")).ToList();
            var host = runtime.Single(item => item.TargetPath == TemplateCatalog.SETUP);
            var wizard = Copy("runtime/" + TemplateCatalog.SETUP, TemplateCatalog.SETUP);
            WindowsBranding.Apply(wizard, plan, input.IconPath, plan.Get("Name") + " Setup");
            runtime[runtime.IndexOf(host)] = host with { SourcePath = wizard };
            if (thumb.Length > 0)
            {
                Authenticode.Sign(uninstaller, thumb, timestamp);
                Authenticode.Sign(wizard, thumb, timestamp);
            }
            foreach (var resource in input.Resources)
            {
                if (!resource.TargetPath.StartsWith("branding/", StringComparison.Ordinal))
                {
                    throw DiagnosticMessage.InvalidData("Diagnostic.BrandingPath", "Brand assets must be under branding/.");
                }
                runtime.Add(resource);
            }
            report?.Invoke(new("Build.Compress", "Compressing wizard and application"));
            using (var stream = new FileStream(setup, FileMode.Append, FileAccess.Write, FileShare.None))
            {
                var instructions = plan with { Signing = new(), Files = [] };
                PackageWriter.Write(stream, instructions, runtime, [.. input.Files, new(uninstaller, "Uninstall.exe")],
                    level, cancellationToken, input.Prerequisites);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (thumb.Length > 0)
            {
                Authenticode.Sign(setup, thumb, timestamp);
            }
            if (key != null)
            {
                var signature = ArtifactSigner.Sign(setup, plan.Get("Id"), plan.Get("Tag"), plan.Get("Architecture"), key);
                ArtifactSigner.Write(setup + ".sig.json", signature);
                if (!ArtifactSigner.Verify(setup, signature, key))
                {
                    throw DiagnosticMessage.InvalidData("Diagnostic.SignatureVerification", "Signature verification failed.");
                }
            }
            report?.Invoke(new("Build.Verify", "Verifying package"));
            using (var package = PackageReader.Open(setup))
            {
                package.Verify(cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (key != null)
            {
                File.Move(setup + ".sig.json", final + ".sig.json");
            }
            try
            {
                File.Move(setup, final);
            }
            catch
            {
                if (key != null)
                {
                    File.Delete(final + ".sig.json");
                }
                throw;
            }
            return final;
        }
        finally
        {
            stage.Delete(true);
        }

        string Copy(string relative, string name)
        {
            var path = Path.Combine(stage.FullName, name);
            File.Copy(Path.Combine(templateDirectory, relative), path);
            File.SetAttributes(path, FileAttributes.Normal);
            return path;
        }

        string Setting(string property, string environment)
        {
            var value = plan.Signing.GetValueOrDefault(property, "");
            return value.Length > 0 ? value : Environment.GetEnvironmentVariable(environment) ?? "";
        }
    }
}
