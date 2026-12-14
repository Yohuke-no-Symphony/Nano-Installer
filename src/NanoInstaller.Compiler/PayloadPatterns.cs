using System.Text;
using System.Text.RegularExpressions;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Compiler;

internal sealed class PayloadPatterns
{
    private readonly List<(string Pattern, Regex Regex)> include;
    private readonly List<(string Pattern, Regex Regex)> exclude;
    private readonly List<(string Pattern, Regex Regex)> required;
    private readonly ScriptDocument script;
    private readonly string section;

    internal PayloadPatterns(ScriptDocument script, PlanItem item)
    {
        this.script = script;
        section = "Files." + item.Id;
        include = Patterns(item, "Include");
        exclude = Patterns(item, "Exclude");
        required = Patterns(item, "Required");
    }

    internal bool Accept(string relative)
    {
        if (include.Count != 0 && !include.Any(match => match.Regex.IsMatch(relative)) || Excluded(relative))
        {
            return false;
        }
        required.RemoveAll(match => match.Regex.IsMatch(relative));
        return true;
    }

    internal bool Excluded(string relative)
    {
        return exclude.Any(match => match.Regex.IsMatch(relative));
    }

    internal void Complete()
    {
        if (required.Count > 0)
        {
            throw script.Error(section, "Required",
                new("Diagnostic.RequiredPatterns", "Unmatched patterns: {0}", string.Join(", ", required.Select(x => x.Pattern))), "NS302");
        }
    }

    private List<(string, Regex)> Patterns(PlanItem item, string key)
    {
        List<(string, Regex)> result = [];
        foreach (var original in item.Get(key).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pattern = original.Replace('\\', '/');
            var expression = new StringBuilder(@"\A");
            for (var index = 0; index < pattern.Length; index++)
            {
                if (pattern.AsSpan(index).StartsWith("**/"))
                {
                    expression.Append("(?:.*/)?");
                    index += 2;
                }
                else if (pattern.AsSpan(index).StartsWith("**"))
                {
                    expression.Append(".*");
                    index++;
                }
                else
                {
                    expression.Append(pattern[index] switch
                    {
                        '*' => "[^/]*",
                        '?' => "[^/]",
                        var literal => Regex.Escape(literal.ToString())
                    });
                }
            }
            try
            {
                WindowsPath.Relative(pattern.Replace('*', '_').Replace('?', '_'));
                result.Add((original, new(expression.Append(@"\z").ToString(),
                    RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                throw script.Error(section, key, new("Diagnostic.InvalidGlob", "Invalid glob '{0}'.", original), "NS301", error);
            }
        }
        return result;
    }
}
