namespace NanoInstaller.Core;

/// <summary>Parses and type-checks expressions once for a compiled plan and its runtime snapshots.</summary>
public sealed class ExpressionProgram
{
    private readonly Dictionary<string, ValueKind> types = new(ExpressionVocabulary.Types, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> definitions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> dependencies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> depths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> resolving = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ExpressionNode> expressions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextTemplate> templates = new(StringComparer.Ordinal);
    private readonly HashSet<string> checkedConditions = new(StringComparer.Ordinal);

    /// <summary>Resolves all computed and choice dependencies, including forward references.</summary>
    public ExpressionProgram(InstallPlan plan)
    {
        Plan = plan;
        foreach (var (key, value) in plan.Variables)
        {
            types.Add(key, plan.VariableTypes.GetValueOrDefault(key) switch
            {
                "int" => ValueKind.Integer,
                "bool" => ValueKind.Boolean,
                "path" or "string" => ValueKind.Text,
                _ => ConditionEvaluator.Infer(value)
            });
        }
        foreach (var (key, expression) in plan.Computed)
        {
            definitions.Add("Computed." + key, expression);
        }
        foreach (var choice in plan.Components)
        {
            definitions.Add("Component." + choice.Id, choice.Get("Condition"));
        }
        foreach (var choice in plan.Tasks)
        {
            definitions.Add("Task." + choice.Id, choice.Get("Condition"));
        }
        foreach (var key in definitions.Keys)
        {
            Bind(key);
        }
    }

    internal InstallPlan Plan { get; }

    private ValueKind Bind(string key)
    {
        if (types.TryGetValue(key, out var type))
        {
            return type;
        }
        if (!resolving.Add(key) || resolving.Count > 64)
        {
            throw ExpressionError.At(0, new("Diagnostic.ExpressionCycle", "Cyclic or excessively deep dependency on '{0}'.", key));
        }
        try
        {
            var computed = key.StartsWith("Computed.", StringComparison.OrdinalIgnoreCase);
            var expression = definitions[key];
            var node = Parse(!computed && string.IsNullOrWhiteSpace(expression) ? "true" : expression);
            var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            type = node.Check((name, offset) => Resolve(name, offset, computed, false, references));
            if (!computed)
            {
                node.RequireBoolean(type);
            }
            var depth = 1 + references.Select(name => depths.GetValueOrDefault(name)).DefaultIfEmpty().Max();
            if (depth > 64)
            {
                throw ExpressionError.At(0, new("Diagnostic.ExpressionCycle", "Cyclic or excessively deep dependency on '{0}'.", key));
            }
            depths.Add(key, depth);
            dependencies.Add(key, references);
            types.Add(key, type);
            return type;
        }
        catch (FormatException error)
        {
            error.Data["Definition"] ??= key;
            throw;
        }
        finally
        {
            resolving.Remove(key);
        }
    }

    private ValueKind Resolve(string name, int offset, bool display, bool uninstall, ISet<string>? references)
    {
        if (uninstall && name.Equals("Uninstall.Cleanup", StringComparison.OrdinalIgnoreCase))
        {
            return ValueKind.Boolean;
        }
        if (!types.ContainsKey(name) && !definitions.ContainsKey(name))
        {
            throw ExpressionError.Unknown(name, offset);
        }
        var type = Bind(name);
        var nested = dependencies.GetValueOrDefault(name);
        if (!display && (ExpressionVocabulary.IsDisplayOnly(name) || nested?.Any(ExpressionVocabulary.IsDisplayOnly) == true))
        {
            throw ExpressionError.At(offset, new("Diagnostic.DisplayOnly", "'{0}' is only available to the wizard.", name));
        }
        references?.Add(name);
        if (nested != null)
        {
            references?.UnionWith(nested);
        }
        return type;
    }

    /// <summary>Checks an operation or UI condition and records all transitive references.</summary>
    public void CheckCondition(string source, bool display = false, bool uninstall = false, ISet<string>? references = null)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return;
        }
        var node = Parse(source);
        node.RequireBoolean(node.Check((name, offset) => Resolve(name, offset, display, uninstall, references)));
    }

    /// <summary>Validates an entire localized template and collects all its runtime variables.</summary>
    public void CheckText(string text, ISet<string>? references = null) =>
        Template(text, references);

    /// <summary>Collects references used by a read-only text binding.</summary>
    public void CollectBinding(string name, ISet<string> references)
    {
        references.Add(name);
        if (dependencies.TryGetValue(name, out var nested))
        {
            references.UnionWith(nested);
        }
    }

    internal ExpressionNode Parse(string source)
    {
        if (!expressions.TryGetValue(source, out var node))
        {
            expressions.Add(source, node = new ExpressionParser(source).Parse());
        }
        return node;
    }

    internal bool ChoiceVisible(string name, Func<string, string> lookup) =>
        string.IsNullOrWhiteSpace(definitions[name]) || bool.Parse(Parse(definitions[name]).Evaluate(lookup));

    internal bool Condition(string source, Func<string, string> lookup, bool display, bool uninstall)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return true;
        }
        var key = (uninstall ? "U" : display ? "D" : "I") + source;
        if (!checkedConditions.Contains(key))
        {
            CheckCondition(source, display, uninstall);
            checkedConditions.Add(key);
        }
        return bool.Parse(Parse(source).Evaluate(lookup));
    }

    internal TextTemplate Template(string text, ISet<string>? references = null)
    {
        if (templates.TryGetValue(text, out var template) && references == null)
        {
            return template;
        }
        template ??= new(text);
        template.Check((name, offset) => Resolve(name, offset, true, false, references));
        templates[text] = template;
        return template;
    }
}
