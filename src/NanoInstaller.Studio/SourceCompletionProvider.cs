using System.Globalization;
using NanoInstaller.Compiler;
using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal static class SourceCompletionProvider
{
    internal static SourceCompletionResult? Complete(string source, int caret, ScriptDocument? script, bool explicitRequest = false)
    {
        var lineStart = source.AsSpan(0, caret).LastIndexOfAny('\r', '\n') + 1;
        var lineEnd = source.IndexOfAny(['\r', '\n'], caret);
        lineEnd = lineEnd < 0 ? source.Length : lineEnd;
        var line = source.AsSpan(lineStart, lineEnd - lineStart).TrimStart();
        var start = lineEnd - line.Length;
        if (caret < start || !explicitRequest && caret == start || line is [';' or '#', ..])
        {
            return null;
        }
        var preceding = source.AsSpan(0, lineStart);
        var row = preceding.Count('\n') + preceding.Count('\r') - preceding.Count("\r\n") + 1;
        script ??= TryParse(source.Remove(lineStart, lineEnd - lineStart));
        if (line.StartsWith("["))
        {
            var nameEnd = WordEnd(source, start + 1, lineEnd);
            var name = source.AsSpan(start + 1, nameEnd - start - 1);
            var dot = name.IndexOf('.');
            var suffix = dot < 0 ? "" : name[dot..].ToString();
            var close = lineEnd - source.AsSpan(nameEnd, lineEnd - nameEnd).TrimStart().Length;
            var end = close < lineEnd && source[close] == ']' ? close + 1 : nameEnd;
            return Match(source, caret, start, end, Headers(script, row, suffix), explicitRequest);
        }

        var section = script is null ? PreviousSection(preceding) :
            row > 1 ? script.Lines[row - 2].Section : "";
        if (section.Length == 0)
        {
            return explicitRequest && line.IsEmpty ? Match(source, caret, start, caret, Headers(script, row, ""), true) : null;
        }
        script ??= ScriptDocument.Parse("");
        var separator = line.IndexOfAny('=', ';');
        var hasAssignment = separator >= 0 && line[separator] == '=';
        var value = hasAssignment ? line[(separator + 1)..].TrimStart() : default;
        var quoted = value.StartsWith("\"");
        var valueStart = lineEnd - value.Length + (quoted ? 1 : 0);
        if (hasAssignment && caret > start + separator)
        {
            var key = line[..separator].TrimEnd().ToString();
            var valueEnd = quoted ? QuotedEnd(source, valueStart, lineEnd) : lineEnd;
            var comment = value.IndexOf(';');
            if (!quoted && comment >= 0)
            {
                valueEnd = valueStart + comment;
            }
            return Values(source, caret, valueStart, valueEnd, script, section, key, quoted, explicitRequest);
        }
        var keys = ProjectOutline.Fields(script, section, includeExisting: false)
            .Where(key => script.Find(section, key) is not { } field || field.Line == row)
            .Select(key => hasAssignment ? key : key + "=");
        var keyEnd = WordEnd(source, start, lineEnd);
        return Match(source, caret, start, keyEnd, keys, explicitRequest, hasAssignment ? valueStart - keyEnd : 0);
    }

    private static IEnumerable<string> Headers(ScriptDocument? script, int row, string suffix)
    {
        foreach (var group in ProjectOutline.Groups)
        {
            var name = group;
            if (ProjectOutline.Multiple.Contains(group))
            {
                name += suffix.Length > 1 ? suffix : ".Item";
                for (var index = 1; suffix.Length <= 1 && Exists(name); index++)
                {
                    name = $"{group}.Item{index}";
                }
            }
            else if (suffix.Length > 0)
            {
                continue;
            }
            if (!Exists(name))
            {
                yield return $"[{name}]";
            }
        }

        bool Exists(string name) => script?.Find(name) is { } header && header.Line != row;
    }

    private static SourceCompletionResult? Values(string source, int caret, int start, int end, ScriptDocument script,
        string section, string key, bool quoted, bool explicitRequest)
    {
        if (caret < start || caret > end)
        {
            return null;
        }
        var prefix = source.AsSpan(start, caret - start);
        var reference = prefix.LastIndexOf("${");
        if (reference >= 0 && !prefix[reference..].Contains('}'))
        {
            start += reference;
            var current = section.Equals("Variables", StringComparison.OrdinalIgnoreCase) ? key : null;
            var variables = script.GetValues("Variables")
                .Where(pair => !pair.Value.StartsWith("runtime:", StringComparison.OrdinalIgnoreCase) &&
                    !pair.Key.Equals(current, StringComparison.OrdinalIgnoreCase) && !pair.Key.Contains('.'))
                .Select(pair => "${" + pair.Key + "}");
            var nameEnd = WordEnd(source, start + 2, end, allowDot: false);
            var close = nameEnd < end && source[nameEnd] == '}' ? nameEnd + 1 : nameEnd;
            return Match(source, caret, start, close, variables, explicitRequest);
        }

        var group = ProjectOutline.Group(section);
        var template = ExpressionVocabulary.SupportsInterpolation(group, key);
        if (template || group == "Computed" ||
            key.Equals("Condition", StringComparison.OrdinalIgnoreCase) && ProjectCompiler.Fields(group).Contains("Condition"))
        {
            if (!InExpression(prefix, template, quoted))
            {
                return null;
            }
            var token = caret;
            while (token > start && IsWordCharacter(source[token - 1]))
            {
                token--;
            }
            if (!explicitRequest && token == caret && caret != start &&
                source[caret - 1] is not ('{' or '(' or ',' or '!' or '=' or '>' or '<' or '&' or '|'))
            {
                return null;
            }
            var symbols = ProjectOutline.RuntimeSymbols(script);
            if (group == "Computed")
            {
                symbols = symbols.Where(name => !name.Equals("Computed." + key, StringComparison.OrdinalIgnoreCase));
            }
            else if (group is not ("Pages" or "Controls" or "Window"))
            {
                symbols = symbols.Where(name => !ExpressionVocabulary.IsDisplayOnly(name));
                if (group == "UninstallActions")
                {
                    symbols = symbols.Append("Uninstall.Cleanup");
                }
            }
            var options = symbols.Concat(ExpressionVocabulary.Functions).Append("true").Append("false");
            return Match(source, caret, token, WordEnd(source, token, end), options, explicitRequest);
        }

        var field = ProjectOutline.Fields(script, section, includeExisting: false)
            .FirstOrDefault(candidate => candidate.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (field is null)
        {
            return null;
        }
        var choices = Choices(script, section, field);
        if (field is "State" or "Supported" or "OnPage")
        {
            var items = source[start..end].Split(',', StringSplitOptions.TrimEntries);
            var current = prefix.Count(',');
            choices = choices.Except(items.Where((_, index) => index != current), StringComparer.OrdinalIgnoreCase);
            start += prefix.LastIndexOf(',') + 1;
            start = end - source.AsSpan(start, end - start).TrimStart().Length;
        }
        return Match(source, caret, start, WordEnd(source, start, end), choices, explicitRequest);
    }

    private static bool InExpression(ReadOnlySpan<char> prefix, bool template, bool quoted)
    {
        var active = !template;
        var quote = '\0';
        for (var index = 0; index < prefix.Length; index++)
        {
            var current = prefix[index];
            if (quoted && current == '"' && index + 1 < prefix.Length && prefix[index + 1] == '"')
            {
                index++;
            }
            if (!active)
            {
                if (prefix[index..].StartsWith("{{{{"))
                {
                    index += 3;
                }
                else if (prefix[index..].StartsWith("{{"))
                {
                    active = true;
                    index++;
                }
            }
            else if (quote != '\0')
            {
                if (current == quote)
                {
                    quote = '\0';
                }
            }
            else if (current is '\'' or '"')
            {
                quote = current;
            }
            else if (template && prefix[index..].StartsWith("}}"))
            {
                active = false;
                index++;
            }
        }
        return active && quote == '\0';
    }

    private static IEnumerable<string> Choices(ScriptDocument script, string section, string field)
    {
        return (ProjectOutline.Group(section), field) switch
        {
            ("Setup", "Architecture") => ["win-x64"],
            ("Layout", "Version") => [LayoutVocabulary.VERSION.ToString(CultureInfo.InvariantCulture)],
            ("Controls", "State") => LayoutVocabulary.States,
            ("Controls", "Parent") => ProjectOutline.EditorChoices(script, section, field)
                .Where(id => script.Get("Controls." + id, "Page").Equals(script.Get(section, "Page"), StringComparison.OrdinalIgnoreCase)),
            ("Languages", "Supported") => ProjectOutline.EditorChoices(script, section, "Default"),
            ("Languages", "Default") when script.Get(section, "Supported") is { Length: > 0 } supported =>
                ProjectOutline.EditorChoices(script, section, field)
                    .Intersect(supported.Split(',', StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase),
            _ => ProjectOutline.EditorChoices(script, section, field)
        };
    }

    private static int QuotedEnd(string source, int start, int end)
    {
        for (var index = start; index < end; index++)
        {
            if (source[index] != '"')
            {
                continue;
            }
            if (index + 1 == end || source[index + 1] != '"')
            {
                return index;
            }
            index++;
        }
        return end;
    }

    private static bool IsWordCharacter(char value, bool allowDot = true) =>
        char.IsAsciiLetterOrDigit(value) || value is '-' or '_' || allowDot && value == '.';

    private static int WordEnd(string source, int index, int end, bool allowDot = true)
    {
        while (index < end && IsWordCharacter(source[index], allowDot))
        {
            index++;
        }
        return index;
    }

    private static SourceCompletionResult? Match(string source, int caret, int start, int end,
        IEnumerable<string> options, bool explicitRequest, int? valueOffset = null)
    {
        if (caret < start || caret > end)
        {
            return null;
        }
        var prefix = source[start..caret];
        var token = source[start..end];
        var matches = options.Where(option => option.Length > 0 && option.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (matches.Length == 0 || !explicitRequest && matches.Contains(token))
        {
            return null;
        }
        return new(source, caret, start, end, matches, valueOffset);
    }

    private static ScriptDocument? TryParse(string source)
    {
        try
        {
            return ScriptDocument.Parse(source);
        }
        catch (ScriptException)
        {
            return null;
        }
    }

    private static string PreviousSection(ReadOnlySpan<char> source)
    {
        while (!(source = source.TrimEnd()).IsEmpty)
        {
            var start = source.LastIndexOfAny('\r', '\n') + 1;
            var line = source[start..].TrimStart();
            if (line.StartsWith("[") && TryParse(line.ToString()) is { } header)
            {
                return header.Lines[0].Section;
            }
            source = source[..start];
        }
        return "";
    }
}
