using System.Text;
using System.Text.RegularExpressions;
using NanoInstaller.Core;

namespace NanoInstaller.Dsl;

/// <summary>Parses and edits a lossless section-based installer project.</summary>
public sealed partial class ScriptDocument
{
    private readonly Dictionary<string, Dictionary<string, ScriptLine>> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ScriptLine> headers = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ScriptLine> lines = [];
    private string newLine = "\n";

    public IReadOnlyList<ScriptLine> Lines => lines;
    public IReadOnlyList<string> Sections => [.. headers.Keys];

    private ScriptDocument()
    {
    }

    /// <summary>Parses a project, rejecting duplicate sections, ambiguous keys and invalid strings.</summary>
    public static ScriptDocument Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var document = new ScriptDocument();
        document.Read(text);
        return document;
    }

    /// <summary>Returns a decoded value, or a fallback for an absent key.</summary>
    public string Get(string section, string key, string fallback = "")
    {
        return Find(section, key)?.Value ?? fallback;
    }

    /// <summary>Returns the values of a section using case-insensitive lookup.</summary>
    public IReadOnlyDictionary<string, string> GetValues(string section)
    {
        return entries.TryGetValue(section, out var fields)
            ? fields.ToDictionary(pair => pair.Key, pair => pair.Value.Value!, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Returns the location of a section header or assignment.</summary>
    public ScriptLine? Find(string section, string? key = null)
    {
        return key is null ? headers.GetValueOrDefault(section) : entries.GetValueOrDefault(section)?.GetValueOrDefault(key);
    }

    /// <summary>Changes one value or inserts a new assignment, retaining comments and surrounding text.</summary>
    public void Set(string section, string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!Identifier().IsMatch(section) || !Identifier().IsMatch(key) || value.IndexOfAny(['\r', '\n', '\0']) >= 0)
        {
            throw new DiagnosticMessage(
                "Diagnostic.InvalidAssignment", "Expected valid section and key names and a single-line value.")
                .CreateException(text => new ArgumentException(text));
        }
        var encoded = Encode(value);
        if (Find(section, key) is { } field)
        {
            if (value == field.Value)
            {
                return;
            }
            var offset = field.ValueColumn - 1;
            var end = offset + field.ValueLength;
            if (encoded.Length == 0 && end < field.Text.Length)
            {
                encoded = "\"\"";
            }
            var replacement = field.Text[..offset] + encoded + field.Text[end..];
            if (field.ValueLength == 0 && field.Comment.Length > 0)
            {
                replacement = replacement.Insert(offset + encoded.Length, " ");
            }
            lines[field.Line - 1] = field with { Text = replacement };
            Read(ToString());
            return;
        }

        var assignment = $"{key}={encoded}";
        if (Find(section) is not { } header)
        {
            var prefix = lines.Count == 0 ? "" : lines[^1].Ending.Length == 0 ? newLine + newLine : newLine;
            Read(ToString() + prefix + $"[{section}]" + newLine + assignment + newLine);
            return;
        }
        var position = entries[section].Values.LastOrDefault()?.Line ?? header.Line;
        var preceding = lines[position - 1];
        var separator = preceding.Ending.Length == 0 ? newLine : "";
        lines[position - 1] = preceding with { Text = preceding.Text + separator + preceding.Ending + assignment };
        Read(ToString());
    }

    /// <summary>Deletes an assignment or the named section without reformatting other sections.</summary>
    public void Remove(string section, string? key = null)
    {
        if (Find(section, key) is not { } field)
        {
            return;
        }
        var index = field.Line - 1;
        var end = index + 1;
        if (key is null)
        {
            while (end < lines.Count && !lines[end].IsHeader)
            {
                end++;
            }
            while (end > index + 1 && lines[end - 1].Key is null)
            {
                end--;
            }
        }
        lines.RemoveRange(index, end - index);
        Read(ToString());
    }

    /// <summary>Produces stable, normalized assignments with original comments and section order.</summary>
    public string Format()
    {
        var result = new StringBuilder();
        var pendingSpace = false;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.Text))
            {
                pendingSpace = true;
                continue;
            }
            if ((pendingSpace || line.IsHeader) && result.Length > 0)
            {
                result.Append(newLine);
            }
            pendingSpace = false;
            if (line.IsHeader)
            {
                result.Append('[').Append(line.Section).Append(']');
            }
            else if (line.Key is not null)
            {
                result.Append(line.Key).Append('=').Append(Encode(line.Value!));
            }
            if (line.Comment.Length > 0)
            {
                if (line.Key is not null || line.IsHeader)
                {
                    result.Append("  ");
                }
                result.Append(line.Comment.TrimEnd());
            }
            result.Append(newLine);
        }
        return result.ToString();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        var result = new StringBuilder();
        foreach (var line in lines)
        {
            result.Append(line.Text).Append(line.Ending);
        }
        return result.ToString();
    }

    private void Read(string text)
    {
        lines.Clear();
        entries.Clear();
        headers.Clear();
        var start = 0;
        var section = "";
        while (start < text.Length)
        {
            var end = text.IndexOfAny(['\r', '\n'], start);
            end = end < 0 ? text.Length : end;
            var length = end == text.Length ? 0 : text.AsSpan(end).StartsWith("\r\n") ? 2 : 1;
            var ending = text.Substring(end, length);
            if (lines.Count == 0 && length > 0)
            {
                newLine = ending;
            }
            var line = ParseLine(text[start..end], ending, section, lines.Count + 1);
            if (line.IsHeader)
            {
                section = line.Section;
                if (!headers.TryAdd(section, line))
                {
                    throw new ScriptException("NS102", line.Line, line.Column,
                        new DiagnosticMessage("Diagnostic.DuplicateSection", "Duplicate section [{0}].", section));
                }
                entries.Add(section, new(StringComparer.OrdinalIgnoreCase));
            }
            else if (line.Key is not null && !entries[section].TryAdd(line.Key, line))
            {
                throw new ScriptException("NS103", line.Line, line.Column,
                    new DiagnosticMessage("Diagnostic.DuplicateKey", "Duplicate key '{0}' in [{1}].", line.Key, section));
            }
            lines.Add(line);
            start = end + length;
        }
    }

    private static ScriptLine ParseLine(string text, string ending, string section, int number)
    {
        var trimmed = text.TrimStart();
        var column = text.Length - trimmed.Length + 1;
        if (text.Contains('\0'))
        {
            throw new ScriptException("NS100", number, text.IndexOf('\0') + 1,
                new DiagnosticMessage("Diagnostic.NulCharacter", "NUL is not allowed."));
        }
        if (trimmed.Length == 0 || trimmed[0] is ';' or '#')
        {
            return new(text, ending, number, column, section, Comment: trimmed);
        }
        if (trimmed[0] == '[')
        {
            var close = trimmed.IndexOf(']');
            var name = close < 0 ? "" : trimmed[1..close].Trim();
            var comment = trimmed[(close + 1)..].TrimStart();
            if (!Identifier().IsMatch(name) || comment.Length > 0 && comment[0] != ';')
            {
                throw new ScriptException("NS101", number, column,
                    new DiagnosticMessage("Diagnostic.SectionHeader", "Expected [Section] or [Section.Id]."));
            }
            return new(text, ending, number, column, name, Comment: comment);
        }
        var equal = text.IndexOf('=');
        var key = equal < 0 ? "" : text[..equal].Trim();
        if (section.Length == 0 || !Identifier().IsMatch(key))
        {
            throw new ScriptException("NS104", number, column,
                new DiagnosticMessage("Diagnostic.Assignment", "Expected Key=Value under a section."));
        }
        var raw = text[(equal + 1)..].TrimStart();
        var offset = text.Length - raw.Length;
        var length = 0;
        string decoded;
        if (raw.StartsWith('"'))
        {
            var buffer = new StringBuilder();
            length = 1;
            while (length < raw.Length)
            {
                if (raw[length] == '"')
                {
                    if (length + 1 == raw.Length || raw[length + 1] != '"')
                    {
                        break;
                    }
                    length++;
                }
                buffer.Append(raw[length++]);
            }
            if (length >= raw.Length)
            {
                throw new ScriptException("NS105", number, offset + 1,
                    new DiagnosticMessage("Diagnostic.UnterminatedString", "Unterminated quoted string."));
            }
            length++;
            decoded = buffer.ToString();
        }
        else
        {
            var separator = raw.IndexOf(';');
            decoded = (separator < 0 ? raw : raw[..separator]).TrimEnd();
            length = decoded.Length;
        }
        var suffix = raw[length..].TrimStart();
        if (suffix.Length > 0 && suffix[0] != ';')
        {
            throw new ScriptException("NS106", number, text.Length - suffix.Length + 1,
                new DiagnosticMessage("Diagnostic.AfterValue", "Unexpected characters after value."));
        }
        return new(text, ending, number, column, section, key, decoded, offset + 1, length, suffix);
    }

    /// <summary>Quotes a parsed single-line assignment value for use in a generated project.</summary>
    public static string Encode(string value)
    {
        return value.Contains(';') || value.Contains('"') || value.Trim() != value
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_-]*(?:\.[A-Za-z0-9_-]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
