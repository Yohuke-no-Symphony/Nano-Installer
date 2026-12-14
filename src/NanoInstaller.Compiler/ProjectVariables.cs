using System.Globalization;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal sealed class ProjectVariables
{
    private const int MAX_LENGTH = 1024 * 1024;
    private const int MAX_DEPTH = 64;
    private const string SECTION = "Variables";
    private readonly Dictionary<string, (bool Runtime, string Type, string Value)> definitions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> resolved = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> resolving = new(StringComparer.OrdinalIgnoreCase);
    private readonly ScriptDocument script;

    internal ProjectVariables(ScriptDocument script, IReadOnlyDictionary<string, string>? defines)
    {
        this.script = script;
        var overrides = defines is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new(defines, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in script.GetValues(SECTION))
        {
            var parts = value.Split(':', 3);
            var runtime = parts[0].Equals("runtime", StringComparison.OrdinalIgnoreCase);
            var typed = parts.Length > 1 && (runtime || parts[0].Equals("build", StringComparison.OrdinalIgnoreCase));
            if (typed && parts.Length < 3)
            {
                throw script.Error(SECTION, name,
                    new("Diagnostic.VariableDefinition", "Expected build:type:default or runtime:type:default."), "NS210");
            }
            var type = typed ? parts[1].ToLowerInvariant() : "string";
            if (type is not ("string" or "bool" or "int" or "path"))
            {
                throw script.Error(SECTION, name, new("Diagnostic.VariableType", "Unsupported type '{0}'.", type), "NS211");
            }
            if (name.Contains('.') || name.ToUpperInvariant() is "TRUE" or "FALSE" or "SCOPE" or "DIRECTORY" or "LANGUAGE"
                or "ALLUSERS" or "DESKTOPSHORTCUT" or "STARTMENUSHORTCUT" or "LAUNCHAPPLICATION")
            {
                throw script.Error(SECTION, name, new("Diagnostic.ReservedVariable", "Reserved variable name."), "NS212");
            }
            var initial = typed ? parts[2] : value;
            if (overrides.Remove(name, out var replacement))
            {
                initial = replacement;
            }
            definitions.Add(name, (runtime, type, initial));
        }
        foreach (var (name, value) in overrides)
        {
            definitions.Add(name, (false, "string", value));
        }
    }

    internal void Bind(InstallPlan plan)
    {
        foreach (var (name, variable) in definitions)
        {
            var value = Resolve(name);
            if (variable.Runtime)
            {
                plan.Variables.Add(name, value);
                plan.VariableTypes.Add(name, variable.Type);
            }
        }
    }

    internal string Expand(string text, string section, string key)
    {
        var start = text.IndexOf("${", StringComparison.Ordinal);
        if (start < 0)
        {
            return text;
        }
        var result = new System.Text.StringBuilder();
        var offset = 0;
        while (start >= 0)
        {
            var end = text.IndexOf('}', start + 2);
            if (end < 0)
            {
                throw script.Error(section, key, new("Diagnostic.IncompleteVariable", "Unclosed variable reference."), "NS213");
            }
            var name = text[(start + 2)..end];
            if (!definitions.TryGetValue(name, out var definition))
            {
                throw script.Error(section, key, new("Diagnostic.UndefinedVariable", "Undefined variable '{0}'.", name), "NS214");
            }
            if (definition.Runtime)
            {
                throw script.Error(section, key,
                    new("Diagnostic.RuntimeVariable", "'{0}' is a runtime variable. Use a binding or condition.", name), "NS215");
            }
            result.Append(text, offset, start - offset).Append(Resolve(name));
            if (result.Length > MAX_LENGTH)
            {
                throw script.Error(section, key, new("Diagnostic.ExpandedLength", "Expanded value is too large."), "NS216");
            }
            offset = end + 1;
            start = text.IndexOf("${", offset, StringComparison.Ordinal);
        }
        return result.Append(text.AsSpan(offset)).ToString();
    }

    internal int SourceOffset(string text, int expandedOffset)
    {
        var offset = expandedOffset;
        var start = text.IndexOf("${", StringComparison.Ordinal);
        while (start >= 0 && start <= offset)
        {
            var end = text.IndexOf('}', start + 2);
            var length = resolved[text[(start + 2)..end]].Length;
            if (offset < start + length)
            {
                return start;
            }
            offset += end + 1 - start - length;
            start = text.IndexOf("${", end + 1, StringComparison.Ordinal);
        }
        return offset;
    }

    private string Resolve(string name)
    {
        if (resolved.TryGetValue(name, out var existing))
        {
            return existing;
        }
        if (!resolving.Add(name) || resolving.Count > MAX_DEPTH)
        {
            throw script.Error(SECTION, name,
                new("Diagnostic.VariableCycle", "Cycle or excessive nesting while resolving '{0}'.", name), "NS217");
        }
        var (_, type, initial) = definitions[name];
        var value = Expand(initial, SECTION, name);
        var valid = type switch
        {
            "bool" => bool.TryParse(value, out _),
            "int" => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
            "path" => !string.IsNullOrWhiteSpace(value) && value.IndexOfAny(['\r', '\n', '\0']) < 0,
            _ => true
        };
        if (!valid)
        {
            throw script.Error(SECTION, name, new("Diagnostic.VariableValue", "Expected a {0} value.", type), "NS218");
        }
        resolving.Remove(name);
        resolved.Add(name, value);
        return value;
    }
}
