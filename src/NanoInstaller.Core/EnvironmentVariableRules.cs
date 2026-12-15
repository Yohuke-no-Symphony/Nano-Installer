namespace NanoInstaller.Core;

/// <summary>Defines named Windows environment variables and their supported installation placeholders.</summary>
public static class EnvironmentVariableRules
{
    private const int MAX_NAME_LENGTH = 16383;
    private const int MAX_VALUE_LENGTH = 32766;

    /// <summary>Checks an environment identifier, reserving PATH for the directory-specific action.</summary>
    public static bool IsName(string name) =>
        name is { Length: > 0 and <= MAX_NAME_LENGTH } && (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && !name.Equals("Path", StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks a nonempty single-line literal before or after substitution.</summary>
    public static bool IsValue(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MAX_VALUE_LENGTH && value.IndexOfAny(['\0', '\n', '\r']) < 0;

    /// <summary>Substitutes the known scope and then the literal directory without interpreting its contents.</summary>
    public static string Expand(string value, string directory, string scope) =>
        value.Replace("{scope}", scope, StringComparison.OrdinalIgnoreCase)
            .Replace("{app}", directory, StringComparison.OrdinalIgnoreCase);
}
