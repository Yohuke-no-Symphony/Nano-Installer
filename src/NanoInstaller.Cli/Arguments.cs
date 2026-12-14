namespace NanoInstaller.Cli;

internal sealed class Arguments
{
    private readonly Dictionary<string, string> options = new(StringComparer.Ordinal);
    internal Dictionary<string, string> Defines { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal bool Json { get; }
    internal bool SyntaxOnly { get; }
    internal string Command { get; }
    internal string File { get; } = "";

    internal Arguments(string[] args)
    {
        Command = args.FirstOrDefault() ?? "--help";
        var allowed = Command switch
        {
            "--version" => new[] { "--templates" },
            "build" => ["--define", "--output", "--templates"],
            "validate" => ["--define", "--syntax-only"],
            "sign" => ["--product", "--tag", "--rid", "--key-env"],
            "verify" => ["--public-key", "--product", "--tag", "--rid"],
            "init" => ["--template"],
            "inspect" or "format" or "--help" => [],
            _ => throw new ArgumentException("Unknown command. Run nano-installer --help.")
        };
        var firstOption = 1;
        if (!Command.StartsWith("--", StringComparison.Ordinal))
        {
            if (args.Length < 2 || args[1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"{Command} expects a file path.");
            }
            File = Path.GetFullPath(args[1]);
            firstOption = 2;
        }
        for (var index = firstOption; index < args.Length; index++)
        {
            var name = args[index];
            if (name == "--json")
            {
                Json = true;
                continue;
            }
            if (!allowed.Contains(name))
            {
                throw new ArgumentException($"Unsupported option {name}.");
            }
            if (name == "--syntax-only")
            {
                SyntaxOnly = true;
                continue;
            }
            if (++index >= args.Length || string.IsNullOrWhiteSpace(args[index]) ||
                args[index].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Missing value for {name}.");
            }
            if (name == "--define")
            {
                var value = args[index].Split('=', 2);
                if (value.Length != 2 || value[0].Length == 0 || !Defines.TryAdd(value[0], value[1]))
                {
                    throw new ArgumentException("Expected a unique --define Name=Value.");
                }
            }
            else if (!options.TryAdd(name, args[index]))
            {
                throw new ArgumentException($"Duplicate argument {name}.");
            }
        }
    }

    internal string? Get(string name) => options.GetValueOrDefault(name);

    internal string Required(string name) => Get(name) ?? throw new ArgumentException($"Missing {name}.");
}
