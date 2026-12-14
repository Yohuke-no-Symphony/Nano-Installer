using System.Globalization;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed class StudioDocument
{
    private const int HISTORY_LIMIT = 150;
    private readonly List<string> previous = [];
    private readonly Stack<string> next = [];
    private string saved;

    internal StudioDocument(string source)
    {
        saved = source;
        Load(source);
    }

    internal event Action? Changed;
    internal string Source { get; private set; } = "";
    internal ScriptDocument? Script { get; private set; }
    internal ScriptException? Diagnostic { get; private set; }
    internal bool CanEditVisually => Script is not null;
    internal bool CanUndo => previous.Count > 0;
    internal bool CanRedo => next.Count > 0;
    internal bool Dirty => saved != Source;

    internal void Reset(string source)
    {
        previous.Clear();
        next.Clear();
        saved = source;
        Load(source);
    }

    internal void MarkSaved(string source)
    {
        saved = source;
        Changed?.Invoke();
    }

    internal void Undo()
    {
        if (CanUndo)
        {
            next.Push(Source);
            var prior = previous[^1];
            previous.RemoveAt(previous.Count - 1);
            Load(prior);
        }
    }

    internal void Redo()
    {
        if (next.TryPop(out var replacement))
        {
            previous.Add(Source);
            Load(replacement);
        }
    }

    internal void Edit(string value)
    {
        if (value == Source)
        {
            return;
        }
        next.Clear();
        if (previous.Count >= HISTORY_LIMIT)
        {
            previous.RemoveAt(0);
        }
        previous.Add(Source);
        Load(value);
    }

    internal bool Set(string section, string key, string value)
    {
        return Modify(script =>
        {
            if (value.Length == 0)
            {
                script.Remove(section, key);
            }
            else
            {
                script.Set(section, key, value);
            }
        });
    }

    internal void Position(string section, int x, int y)
    {
        Modify(script =>
        {
            script.Set(section, "X", x.ToString(CultureInfo.InvariantCulture));
            script.Set(section, "Y", y.ToString(CultureInfo.InvariantCulture));
        });
    }

    internal bool Modify(Action<ScriptDocument> mutation)
    {
        if (!CanEditVisually)
        {
            return false;
        }
        var copy = ScriptDocument.Parse(Source);
        mutation(copy);
        Edit(copy.ToString());
        return true;
    }

    private void Load(string text)
    {
        Source = text;
        Diagnostic = null;
        try
        {
            Script = ScriptDocument.Parse(text);
        }
        catch (ScriptException error)
        {
            Script = null;
            Diagnostic = error;
        }
        Changed?.Invoke();
    }
}
