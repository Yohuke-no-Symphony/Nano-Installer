namespace NanoInstaller.Core;

/// <summary>Evaluates effective choices and lazily computes values for one immutable set of inputs.</summary>
public sealed class RuntimeState
{
    private readonly ExpressionProgram program;
    private readonly Dictionary<string, string> values;
    private readonly Dictionary<string, bool> requested = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> visible = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool presentation;

    /// <summary>Creates a snapshot. Only the wizard supplies display-only environment values.</summary>
    public RuntimeState(ExpressionProgram program, SelectionInput input, IReadOnlyDictionary<string, string>? environment = null)
    {
        this.program = program;
        var plan = program.Plan;
        presentation = environment != null;
        values = new(plan.Variables, StringComparer.OrdinalIgnoreCase);
        if (input.Variables != null)
        {
            foreach (var (key, value) in input.Variables)
            {
                if (plan.Variables.ContainsKey(key))
                {
                    values[key] = value;
                }
            }
        }
        values["Scope"] = input.AllUsers ? "AllUsers" : "CurrentUser";
        values["Directory"] = input.Directory;
        values["Language"] = input.Language;
        values["Task.DesktopShortcut"] = input.DesktopShortcut.ToString();
        values["Task.StartMenuShortcut"] = input.StartMenuShortcut.ToString();
        values["LaunchApplication"] = input.LaunchApplication.ToString();
        foreach (var field in new[] { "Id", "Name", "Publisher", "Version" })
        {
            values["Product." + field] = plan.Get(field);
        }
        Register(plan.Components, "Component.", input.Components);
        Register(plan.Tasks, "Task.", input.Tasks);
        Components = Active(plan.Components, "Component.");
        Tasks = Active(plan.Tasks, "Task.");
        if (environment != null)
        {
            foreach (var (name, value) in environment)
            {
                if (ExpressionVocabulary.IsDisplayOnly(name))
                {
                    values[name] = value;
                }
            }
            values["Selection.Components"] = Names(plan.Components, "Component.");
            values["Selection.Tasks"] = Names(plan.Tasks, "Task.");
        }
    }

    public string[] Components { get; }
    public string[] Tasks { get; }

    private void Register(IEnumerable<PlanItem> choices, string prefix, IReadOnlyList<string>? selected)
    {
        var ids = selected?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in choices)
        {
            requested.Add(prefix + item.Id, item.Get("Required").Equals("true", StringComparison.OrdinalIgnoreCase)
                || (ids?.Contains(item.Id) ?? item.Get("Selected").Equals("true", StringComparison.OrdinalIgnoreCase)));
        }
    }

    private string[] Active(IEnumerable<PlanItem> choices, string prefix) =>
        choices.Where(item => bool.Parse(Lookup(prefix + item.Id))).Select(item => item.Id).ToArray();

    private string Names(IEnumerable<PlanItem> choices, string prefix) => string.Join(", ",
        choices.Where(item => bool.Parse(values[prefix + item.Id]))
            .Select(item => item.Get("Name." + values["Language"], item.Get("Name", item.Id))));

    /// <summary>Returns whether a choice can participate independently of its checked state.</summary>
    public bool IsVisible(string name) => visible.Contains(name);

    /// <summary>Reads a bound value without interpreting the contents as a new expression.</summary>
    public string Get(string name, string fallback = "") =>
        values.TryGetValue(name, out var value) ? value :
        name.StartsWith("Computed.", StringComparison.OrdinalIgnoreCase) && program.Plan.Computed.ContainsKey(name[9..])
            ? Lookup(name) : fallback;

    private string Lookup(string name)
    {
        if (values.TryGetValue(name, out var value))
        {
            return value;
        }
        if (requested.TryGetValue(name, out var selected))
        {
            var available = program.ChoiceVisible(name, Lookup);
            if (available)
            {
                visible.Add(name);
            }
            value = (available && selected).ToString();
        }
        else if (name.StartsWith("Computed.", StringComparison.OrdinalIgnoreCase))
        {
            value = program.Parse(program.Plan.Computed[name[9..]]).Evaluate(Lookup);
        }
        else
        {
            throw ExpressionError.Unknown(name, 0);
        }
        values.Add(name, value);
        return value;
    }

    /// <summary>Evaluates a condition in this snapshot's scope.</summary>
    public bool Matches(string condition) => program.Condition(condition, Lookup, presentation, false);

    /// <summary>Filters cleanup candidates for a future explicit opt-in. Consent is never persisted.</summary>
    public bool AllowsCleanup(string condition) => program.Condition(condition,
        name => name.Equals("Uninstall.Cleanup", StringComparison.OrdinalIgnoreCase) ? "True" : Lookup(name), false, true);

    /// <summary>Renders a compiled template without recursively expanding the interpolated values.</summary>
    public string Render(string text) => text.Contains("{{", StringComparison.Ordinal) || text.Contains("}}}}", StringComparison.Ordinal)
        ? program.Template(text).Render(Lookup) : text;
}
