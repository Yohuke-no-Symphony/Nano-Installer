using System.Globalization;

namespace NanoInstaller.Engine;

internal sealed class UninstallSession(InstallRecord record, Func<bool, bool> registeredOrPending)
{
    internal bool Silent { get; init; }
    internal bool Elevated { get; init; }
    internal bool Recovering { get; init; }
    internal required string ApplicationData { get; init; }
    internal Func<string, IDisposable>? PinDirectory { get; init; }

    internal string Language { get; } = (record.Options.Language ?? CultureInfo.CurrentUICulture.Name).Split('-')[0] switch
    {
        "zh" => "zh-CN",
        "ja" => "ja-JP",
        _ => "en-US"
    };

    internal string CleanupLabel => record.CleanupText.GetValueOrDefault("CleanupText." + Language,
        record.CleanupText.GetValueOrDefault("CleanupText", Language switch
        {
            "zh-CN" => "同时删除当前用户的应用数据",
            "ja-JP" => "現在のユーザーのアプリデータも削除する",
            _ => "Also delete app data for the current user"
        }));

    internal bool Run(Func<IReadOnlyList<string>, UninstallChoice> confirm, Action uninstall, Action<string> warn)
    {
        var targets = AvailableTargets();
        var choice = Silent ? UninstallChoice.KeepData : confirm(Array.AsReadOnly(targets));
        if (choice == UninstallChoice.Cancel)
        {
            return false;
        }
        uninstall();
        if (choice != UninstallChoice.RemoveData || targets.Length == 0)
        {
            return true;
        }
        List<string> failures = [];
        try
        {
            using var lease = InstallationEngine.Lock(record.Id);
            foreach (var target in targets)
            {
                if (registeredOrPending(false) || registeredOrPending(true))
                {
                    break;
                }
                try
                {
                    ProductDataCleanup.Remove(target, PinDirectory);
                }
                catch (Exception error)
                {
                    failures.Add($"{target}{Environment.NewLine}{error.Message}");
                }
            }
        }
        catch (Exception error)
        {
            failures.Add($"{string.Join(Environment.NewLine, targets)}{Environment.NewLine}{error.Message}");
        }
        if (failures.Count != 0)
        {
            warn(string.Join(Environment.NewLine + Environment.NewLine, failures));
        }
        return true;
    }

    private string[] AvailableTargets()
    {
        if (Silent || Elevated || Recovering || record.UninstallActions.Length == 0 || string.IsNullOrWhiteSpace(CleanupLabel))
        {
            return [];
        }
        try
        {
            return registeredOrPending(!record.AllUsers) ? [] : ProductDataCleanup.Targets(record, ApplicationData);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or System.Security.SecurityException)
        {
            return [];
        }
    }
}
