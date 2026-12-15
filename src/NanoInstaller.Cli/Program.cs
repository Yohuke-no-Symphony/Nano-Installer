using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NanoInstaller.Compiler;
using NanoInstaller.Dsl;
using NanoInstaller.Packaging;
using NanoInstaller.Signing;

namespace NanoInstaller.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        try
        {
            var command = new Arguments(args);
            var result = Execute(command, cts.Token);
            Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions
            {
                WriteIndented = !command.Json,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
            return 0;
        }
        catch (Exception error)
        {
            var code = error switch
            {
                ScriptException => 3,
                ArgumentException => 2,
                InvalidDataException or CryptographicException or JsonException or BadImageFormatException => 4,
                OperationCanceledException => 130,
                _ => 1
            };
            var diagnostic = error as ScriptException;
            Console.Error.WriteLine(args.Contains("--json") ? JsonSerializer.Serialize(new
            {
                exitCode = code, error = error.Message, code = diagnostic?.Code,
                line = diagnostic?.Line, column = diagnostic?.Column
            }) : error.Message);
            return code;
        }
    }

    private static object Execute(Arguments args, CancellationToken token)
    {
        var path = args.File;
        var templates = args.Get("--templates") ?? TemplateCatalog.DefaultDirectory;
        switch (args.Command)
        {
            case "--help":
                return new
                {
                    usage = "nano-installer <command> [--json]",
                    commands = new[]
                    {
                        "--version [--templates dir]", "init file.nsiw [--template Modern|Classic|Brand|Minimal|Quick|Components|Blank]", "format file.nsiw",
                        "validate file.nsiw [--define Name=Value] [--syntax-only]",
                        "build file.nsiw [--define Name=Value] [--output dir] [--templates dir]",
                        "inspect setup.exe", "verify setup.exe",
                        "sign artifact --product id --tag tag --rid rid [--key-env var]",
                        "verify artifact --public-key key.pem --product id --tag tag --rid rid"
                    }
                };
            case "--version":
                string? error = null;
                try
                {
                    TemplateCatalog.Validate(templates);
                }
                catch (Exception failure)
                {
                    error = failure.Message;
                }
                return new { version = TemplateCatalog.VERSION, protocol = TemplateCatalog.PROTOCOL, layoutVersions = new[] { 1, NanoInstaller.Core.LayoutVocabulary.VERSION }, templateReady = error == null, error };
            case "init":
                File.Copy(ProjectTemplates.Resolve(args.Get("--template") ?? "Modern"), path);
                return new { path };
            case "format":
                var text = ScriptDocument.Parse(File.ReadAllText(path, new UTF8Encoding(false, true))).Format();
                ScriptDocument.Parse(text);
                var temporary = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllText(temporary, text, new UTF8Encoding(false));
                    File.Move(temporary, path, true);
                }
                finally
                {
                    File.Delete(temporary);
                }
                return new { path };
            case "validate":
                var project = ProjectCompiler.Compile(path, args.Defines, !args.SyntaxOnly);
                return new { product = project.Plan.Get("Id"), scanned = !args.SyntaxOnly, files = project.Files.Count,
                    prerequisites = project.Plan.Prerequisites.Count };
            case "build":
                var watch = Stopwatch.StartNew();
                var input = ProjectCompiler.Compile(path, args.Defines);
                var directory = args.Get("--output") ?? Path.Combine(Path.GetDirectoryName(path)!, "out");
                var built = PackageBuilder.Build(input, directory, templates, cancellationToken: token);
                using (var installer = PackageReader.Open(built))
                {
                    return new { path = built, bytes = new FileInfo(built).Length, installer.PayloadBytes,
                        installer.RuntimeBytes, installer.PrerequisiteBytes, installer.UninstallerBytes, installer.OverheadBytes, elapsedMs = watch.ElapsedMilliseconds };
                }
            case "sign":
                var keyName = args.Get("--key-env") ?? "NANO_SIGN_KEY";
                var privateKey = Environment.GetEnvironmentVariable(keyName)
                    ?? throw new ArgumentException($"Missing environment variable {keyName}.");
                using (var key = ArtifactSigner.LoadKey(privateKey))
                {
                    var signature = ArtifactSigner.Sign(path, args.Required("--product"), args.Required("--tag"), args.Required("--rid"), key);
                    if (!ArtifactSigner.Verify(path, signature, key))
                    {
                        throw new CryptographicException("Signature verification failed.");
                    }
                    ArtifactSigner.Write(path + ".sig.json", signature);
                    return new { signature = path + ".sig.json" };
                }
            case "verify" when args.Get("--public-key") is { } publicKey:
                using (var key = ArtifactSigner.LoadKey(publicKey))
                {
                    var signature = ArtifactSigner.Read(path + ".sig.json");
                    if (args.Required("--product") != signature.ProductId || args.Required("--tag") != signature.Tag ||
                        args.Required("--rid") != signature.Rid || !ArtifactSigner.Verify(path, signature, key))
                    {
                        throw new CryptographicException("The artifact or signed release identity does not match.");
                    }
                    return new { verified = true, signature.ProductId, signature.Tag, signature.Rid };
                }
            case "verify":
                if (args.Get("--tag") != null || args.Get("--product") != null || args.Get("--rid") != null)
                {
                    throw new ArgumentException("Release identity verification requires --public-key.");
                }
                using (var reader = PackageReader.Open(path))
                {
                    reader.Verify(token);
                    return new { inventoryVerified = true, files = reader.Files.Count, prerequisites = reader.Prerequisites.Count };
                }
            case "inspect":
                using (var reader = PackageReader.Open(path))
                {
                    return new { reader.Plan, reader.Files, reader.Prerequisites, reader.PrerequisiteBytes,
                        reader.PayloadBytes, reader.OverheadBytes, reader.RuntimeBytes, reader.UninstallerBytes };
                }
            default:
                throw new ArgumentException("Unknown command.");
        }
    }
}
