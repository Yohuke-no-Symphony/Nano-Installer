using Avalonia.Media;

namespace NanoInstaller.Wizard;

internal sealed record WizardStep(string Index, string Title, IBrush Background, IBrush Foreground);
