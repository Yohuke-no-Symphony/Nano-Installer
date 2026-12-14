using System.Globalization;

namespace NanoInstaller.Core;

/// <summary>Describes a diagnostic or progress event independently of the presentation language.</summary>
public sealed record DiagnosticMessage(string Key, string Template, params object[] Arguments)
{
    public string Context { get; init; } = "";
    public string English => string.Format(CultureInfo.CurrentCulture, Template, Arguments);

    /// <summary>Prefixes a rendered detail with the original project section and key when applicable.</summary>
    public string Format(string detail) => Context.Length == 0 ? detail : $"{Context}: {detail}";

    /// <summary>Associates a diagnostic with an exception without changing its type or original text.</summary>
    public T Attach<T>(T error) where T : Exception
    {
        error.Data[typeof(DiagnosticMessage)] = this;
        return error;
    }

    /// <summary>Retrieves a diagnostic when the producing library supplied one.</summary>
    public static DiagnosticMessage? From(Exception error) => error.Data[typeof(DiagnosticMessage)] as DiagnosticMessage;

    /// <summary>Creates an exception with its original English text and the corresponding translation arguments.</summary>
    public T CreateException<T>(Func<string, T> create) where T : Exception => Attach(create(Format(English)));

    /// <summary>Reports invalid input data with its original exception contract.</summary>
    public static InvalidDataException InvalidData(string key, string template, params object[] arguments) =>
        new DiagnosticMessage(key, template, arguments).CreateException(text => new InvalidDataException(text));
}
