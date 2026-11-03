using System.Windows.Input;
using FileSorter.Localization;

namespace FileSorter.ViewModels;

/// <summary>UI language (EN/RU) and the selected folder's folder-name language.</summary>
public partial class MainViewModel
{
    /// <summary>The UI language changed: windows are recreated to pick up the new texts.</summary>
    public event Action? LanguageChanged;

    /// <summary>The UI language: "en" or "ru" (<see cref="Strings.Language"/>).</summary>
    public string Language => Strings.Language;

    /// <summary>The title bar button: the current language.</summary>
    public string LanguageButtonText => Strings.Language.ToUpperInvariant();

    private RelayCommand? _toggleLanguageCommand;
    public ICommand ToggleLanguageCommand => _toggleLanguageCommand ??= new RelayCommand(_ =>
        SetLanguage(Strings.Language == Strings.English ? Strings.Russian : Strings.English));

    /// <summary>Switches the UI language and remembers it; folder names on disk keep their profiles' languages.</summary>
    public void SetLanguage(string language)
    {
        if (!Strings.Languages.Contains(language)) return;
        _settings.Language = language;
        SaveSettingsInBackground();
        if (language == Strings.Language) return;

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
