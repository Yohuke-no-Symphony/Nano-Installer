using CommunityToolkit.Mvvm.Input;
using NanoInstaller.Dsl;

namespace NanoInstaller.Studio;

internal sealed partial class StudioViewModel
{
    internal Func<Task>? SaveTemplateAction { get; set; }

    [RelayCommand]
    private Task SaveTemplateAsync() => CanEdit && UsesLayout && SaveTemplateAction != null
        ? SaveTemplateAction() : Task.CompletedTask;

    [RelayCommand]
    private void ConvertLayout()
    {
        if (!CanEdit || UsesLayout)
        {
            return;
        }
        try
        {
            var converted = LegacyLayoutConverter.Convert(Source);
            ScriptDocument.Parse(converted);
            ApplyLayoutSource(converted);
            SetMode("Designer");
        }
        catch (Exception error) when (error is ScriptException or ArgumentException or IOException or
            InvalidDataException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            Report(error);
            Alert = Labels.Describe(error);
        }
    }
}
