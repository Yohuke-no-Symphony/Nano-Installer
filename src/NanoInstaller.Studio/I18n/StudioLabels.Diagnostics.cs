using NanoInstaller.Core;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed partial record StudioLabels
{
    internal string Describe(Exception error)
    {
        if (DiagnosticMessage.From(error) is not { } message)
        {
            return FormatText("Error.Operation", error.Message);
        }
        var detail = Describe(message);
        return error is ScriptException script
            ? $"{script.Line}:{script.Column} [{script.Code}] {detail}" : detail;
    }

    internal string Describe(DiagnosticMessage message) =>
        message.Format(string.Format(Get(message.Key, message.Template), message.Arguments));
}
