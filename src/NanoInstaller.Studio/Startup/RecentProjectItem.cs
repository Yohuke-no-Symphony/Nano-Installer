using System.Globalization;
using CommunityToolkit.Mvvm.Input;

namespace NanoInstaller.Studio;

internal sealed class RecentProjectItem(RecentProject entry, StartupLabels labels, Func<string, Task> open, Action<string> remove)
{
    public string Path => entry.Path;
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    public bool IsMissing { get; } = !File.Exists(entry.Path);
    public string Detail => IsMissing ? labels.Unavailable :
        entry.OpenedAt.ToLocalTime().ToString("d", CultureInfo.GetCultureInfo(labels.Studio.Language));
    public string RemoveLabel => labels.Remove;
    public IAsyncRelayCommand OpenCommand { get; } = new AsyncRelayCommand(() => open(entry.Path));
    public IRelayCommand RemoveCommand { get; } = new RelayCommand(() => remove(entry.Path));
}
