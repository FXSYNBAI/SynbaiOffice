namespace Synbai.Office;

/// <summary>Resolves bundled spelling dictionaries without probing external office applications.</summary>
internal static class AppResolver
{
    private static readonly Dictionary<string, WeCantSpell.Hunspell.WordList> LoadedDictionaries = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object DictionaryLock = new();

    public static string? DictionaryPath(string languageCode)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "assets", "dictionaries", languageCode, languageCode + ".dic");
        return File.Exists(path) ? path : null;
    }

    public static WeCantSpell.Hunspell.WordList? LoadDictionary(string languageCode)
    {
        lock (DictionaryLock)
        {
            if (LoadedDictionaries.TryGetValue(languageCode, out var cached)) return cached;
            var dictionaryPath = DictionaryPath(languageCode);
            var affixPath = Path.ChangeExtension(dictionaryPath, ".aff");
            if (dictionaryPath is null || !File.Exists(affixPath)) return null;
            var dictionary = WeCantSpell.Hunspell.WordList.CreateFromFiles(dictionaryPath, affixPath);
            LoadedDictionaries[languageCode] = dictionary;
            return dictionary;
        }
    }
}
