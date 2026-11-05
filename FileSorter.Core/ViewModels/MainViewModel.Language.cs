using FileSorter.Localization;
using FileSorter.Services;

namespace FileSorter.ViewModels;

/// <summary>UI language (EN/RU) and the selected folder's folder-name language.</summary>
public partial class MainViewModel
{
    /// <summary>The UI language changed: windows are recreated to pick up the new texts.</summary>
    public event Action? LanguageChanged;

    /// <summary>The UI language: "en" or "ru" (<see cref="Strings.Language"/>).</summary>
    public string Language => Strings.Language;

    /// <summary>The language setting meaning "like Windows" (<see cref="AppSettings.Language"/> = null).</summary>
    public const string SystemLanguage = "system";

    /// <summary>Choices of the settings window: like Windows, English, Russian.</summary>
    public IReadOnlyList<string> LanguageSettings { get; } = [SystemLanguage, Strings.English, Strings.Russian];

    /// <summary>The chosen language: <see cref="SystemLanguage"/>, "en" or "ru".</summary>
    public string LanguageSetting
    {
        get => _settings.Language ?? SystemLanguage;
        set => SetLanguage(value == SystemLanguage ? null : value);
    }

    /// <summary>
    /// Switches the UI language (null = like Windows) and remembers it; folder names on disk keep
    /// their profiles' languages.
    /// </summary>
    public void SetLanguage(string? language)
    {
        if (language != null && !Strings.Languages.Contains(language)) return;
        if (_settings.Language != language)
        {
            _settings.Language = language;
            OnPropertyChanged(nameof(LanguageSetting));
            SaveSettingsInBackground();
        }
        if (Strings.Resolve(language) == Strings.Language) return;

        Strings.SetLanguage(language);
        if (_pinnedStatus == null && !IsScanning && !IsOrganizing)
            StatusText = Strings.Get("Status.CheckFolder");
        OnPropertyChanged(string.Empty); // every computed text
        RefreshHistory();
        RefreshPreviewDeferred();        // preview roots and the "+N more" entry
        LanguageChanged?.Invoke();
    }

    public IReadOnlyList<string> FolderLanguages => Strings.Languages;

    /// <summary>
    /// Language of the folder names the selected folder's organize creates (Documents / Документы).
    /// Changing it doesn't rename folders already made.
    /// </summary>
    public string FolderLanguage
    {
        get => _profile.FolderLanguage ?? Strings.English;
        set
        {
            if (!Strings.Languages.Contains(value)) return;
            if (SetProfileValue(_profile.FolderLanguage ?? Strings.English, value, (p, v) => p.FolderLanguage = v))
                RefreshPreviewDeferred();
        }
    }
}
