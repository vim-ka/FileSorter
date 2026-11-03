using System.Globalization;
using System.Resources;

namespace FileSorter.Localization;

/// <summary>
/// UI texts in English and Russian (<c>Strings.resx</c> / <c>Strings.ru.resx</c>). The UI language is
/// set once at startup and on a switch (windows are then recreated); folder names on disk use the
/// language of each folder's profile instead (<see cref="GetIn"/>). Thread-safe to read.
/// </summary>
public static class Strings
{
    public const string English = "en";
    public const string Russian = "ru";
    public static readonly IReadOnlyList<string> Languages = [English, Russian];

    private static readonly ResourceManager Resources =
        new("FileSorter.Localization.Strings", typeof(Strings).Assembly);

    private static volatile CultureInfo _culture = CultureInfo.GetCultureInfo(English);

    /// <summary>The UI language: <see cref="English"/> or <see cref="Russian"/>.</summary>
    public static string Language => _culture.TwoLetterISOLanguageName;

    /// <summary>Formats dates and numbers of UI texts.</summary>
    public static CultureInfo Culture => _culture;

    /// <summary>A supported language; anything else (empty = "like Windows") follows the system UI language.</summary>
    public static string Resolve(string? setting) =>
        setting is English or Russian ? setting
        : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == Russian ? Russian : English;

    public static void SetLanguage(string? language) => _culture = CultureInfo.GetCultureInfo(Resolve(language));

    public static string Get(string key) => GetIn(Language, key);

    /// <summary>The text in a given language; the key itself if it is missing (tests make sure none is).</summary>
    public static string GetIn(string language, string key) =>
        Resources.GetString(key, CultureInfo.GetCultureInfo(Resolve(language))) ?? key;

    public static string Format(string key, params object?[] args) => string.Format(_culture, Get(key), args);

    /// <summary>"3 files" / "3 файла": <paramref name="key"/>.One / .Few / .Many by the language's plural rules.</summary>
    public static string Count(int n, string key) => string.Format(_culture, Get($"{key}.{PluralForm(n, Language)}"), n);

    public static string PluralForm(int n, string language)
    {
        n = Math.Abs(n);
        if (language != Russian) return n == 1 ? "One" : "Many";
        int last = n % 10, lastTwo = n % 100;
        if (last == 1 && lastTwo != 11) return "One";
        if (last is >= 2 and <= 4 && lastTwo is < 12 or > 14) return "Few";
        return "Many";
    }

    /// <summary>Display name of an enum value ("Enum.RuleField.Name"), or the value itself.</summary>
    public static string EnumName(Enum value)
    {
        var key = $"Enum.{value.GetType().Name}.{value}";
        var text = Get(key);
        return text == key ? value.ToString() : text;
    }

    /// <summary>All keys of a language's own resource file (no fallback) — for the completeness test.</summary>
    internal static IReadOnlyDictionary<string, string> AllIn(string language)
    {
        var culture = language == English ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        var result = new Dictionary<string, string>();
        if (set == null) return result;
        foreach (System.Collections.DictionaryEntry entry in set)
            if (entry.Value is string value) result[(string)entry.Key] = value;
        return result;
    }
}
