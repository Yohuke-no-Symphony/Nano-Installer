using System.Globalization;

namespace NanoInstaller.Studio;

internal sealed class LocalizationService(LocalizationCatalog catalog, CultureInfo systemCulture)
{
    internal static LocalizationService Installed { get; } = new(
        LocalizationCatalog.Load(Path.Combine(AppContext.BaseDirectory, "i18n")), CultureInfo.CurrentUICulture);

    internal LocalizationCatalog Catalog { get; } = catalog;
    internal string Resolve(string preference) => Catalog.Resolve(preference, systemCulture);
    internal StudioLabels Labels(string preference) => new(Resolve(preference), Catalog);
}
