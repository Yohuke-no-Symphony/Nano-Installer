using NanoInstaller.Core;

namespace NanoInstaller.Compiler;

internal sealed partial class PlanValidator
{
    private void CheckExpressions()
    {
        try
        {
            expressions = new(plan);
        }
        catch (FormatException error) when (error.Data["Definition"] is string key)
        {
            var parts = key.Split('.', 2);
            var computed = parts[0].Equals("Computed", StringComparison.OrdinalIgnoreCase);
            var section = computed ? "Computed" : parts[0] + "s." + parts[1];
            throw script.WrapError(section, computed ? parts[1] : "Condition", "NS240", error, projectVariables);
        }
        CheckText("Window", "Window", plan.Window);
        foreach (var page in plan.Pages)
        {
            CheckText("Pages", "Pages." + page.Id, page.Values);
        }
        foreach (var control in plan.Controls)
        {
            CheckText("Controls", "Controls." + control.Id, control.Values);
        }
    }

    private void CheckText(string group, string section, Dictionary<string, string> values)
    {
        foreach (var (key, text) in values)
        {
            if (!ExpressionVocabulary.SupportsInterpolation(group, key) || !text.Contains("{{", StringComparison.Ordinal))
            {
                continue;
            }
            try
            {
                expressions.CheckText(text, layoutReferences);
            }
            catch (FormatException error)
            {
                throw script.WrapError(section, key, "NS241", error, projectVariables);
            }
        }
    }
}
