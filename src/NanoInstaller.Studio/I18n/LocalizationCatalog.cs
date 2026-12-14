using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace NanoInstaller.Studio;

internal sealed class LocalizationCatalog
{
    internal const string ENGLISH = "en-US";
    private readonly FrozenDictionary<string, LanguagePack> packs;

    private LocalizationCatalog(IEnumerable<LanguagePack> languages, List<string> diagnostics)
    {
        packs = languages.ToFrozenDictionary(pack => pack.Info.LanguageID, StringComparer.OrdinalIgnoreCase);
        Languages = packs.Values.Select(pack => pack.Info)
            .OrderBy(info => info.LanguageID switch { "zh-CN" => 0, ENGLISH => 1, "ja-JP" => 2, _ => 3 })
            .ThenBy(info => info.LanguageID, StringComparer.Ordinal).ToArray();
        Diagnostics = diagnostics.AsReadOnly();
    }

    internal IReadOnlyList<LanguageInfo> Languages { get; }
    internal IReadOnlyList<string> Diagnostics { get; }

    internal static LocalizationCatalog Load(string directory)
    {
        using var english = typeof(LocalizationCatalog).Assembly.GetManifestResourceStream("Studio.English")!;
        var baseline = LanguagePackReader.Read(english);
        var loaded = new List<(string Path, LanguagePack Pack)>();
        var diagnostics = new List<string>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
            {
                try
                {
                    var pack = LanguagePackReader.Read(path);
                    foreach (var (key, text) in pack.Strings)
                    {
                        if (baseline.Strings.TryGetValue(key, out var original) &&
                            CompositeFormat.Parse(text).MinimumArgumentCount != CompositeFormat.Parse(original).MinimumArgumentCount)
                        {
                            throw new InvalidDataException($"Invalid format arguments: {key}");
                        }
                    }
                    loaded.Add((path, pack));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                    or System.Text.Json.JsonException or FormatException or CultureNotFoundException)
                {
                    diagnostics.Add($"{path}: {error.Message}");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add($"{directory}: {error.Message}");
        }

        var valid = new List<LanguagePack>();
        foreach (var group in loaded.GroupBy(item => item.Pack.Info.LanguageID, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() > 1)
            {
                diagnostics.AddRange(group.Select(item => $"{item.Path}: duplicate LanguageID '{group.Key}'."));
                continue;
            }
            var pack = group.Single().Pack;
            if (group.Key == ENGLISH)
            {
                var defaults = baseline.Strings.Concat(pack.Strings).ToFrozenDictionary(StringComparer.Ordinal);
                pack = pack with { Strings = defaults };
            }
            valid.Add(pack);
        }
        if (!valid.Any(pack => pack.Info.LanguageID == ENGLISH))
        {
            diagnostics.Add($"{directory}: missing {ENGLISH}.json");
            valid.Add(baseline);
        }
        return new(valid, diagnostics);
    }

    internal string Resolve(string preference, CultureInfo system)
    {
        if (packs.TryGetValue(preference, out var selected))
        {
            return selected.Info.LanguageID;
        }
        for (var culture = system; !culture.Equals(CultureInfo.InvariantCulture); culture = culture.Parent)
        {
            if (packs.TryGetValue(culture.Name, out var match))
            {
                return match.Info.LanguageID;
            }
        }
        return Languages.FirstOrDefault(info => CultureInfo.GetCultureInfo(info.LanguageID).TwoLetterISOLanguageName
            == system.TwoLetterISOLanguageName)?.LanguageID ?? ENGLISH;
    }

    internal string Get(string language, string key, string? fallback = null)
    {
        if (packs.TryGetValue(language, out var pack) && pack.Strings.TryGetValue(key, out var value))
        {
            return value;
        }
        return packs[ENGLISH].Strings.GetValueOrDefault(key, fallback ?? key);
    }
}
