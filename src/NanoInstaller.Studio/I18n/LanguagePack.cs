using System.Collections.Frozen;

namespace NanoInstaller.Studio;

internal sealed record LanguagePack(LanguageInfo Info, FrozenDictionary<string, string> Strings);
