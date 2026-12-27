using System.Collections.ObjectModel;
using System.Windows.Input;
using FileSorter.Localization;
using FileSorter.Models;
using FileSorter.Services;

namespace FileSorter.ViewModels;

/// <summary>A file type of the auto-organize screen: ticked = the folder's auto runs take these files.</summary>
public sealed class AutoCategoryItem : ObservableObject
{
    private readonly Action<AutoCategoryItem> _changed;
    private bool _isSelected;

    public AutoCategoryItem(string key, bool isSelected, Action<AutoCategoryItem> changed)
    {
        Key = key;
        _isSelected = isSelected;
        _changed = changed;
    }

    /// <summary>English category key (<see cref="FolderProfile.DisabledCategories"/>).</summary>
    public string Key { get; }

    public string DisplayName => FolderNames.Category(Key, Strings.Language);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
                _changed(this);
        }
    }
}

/// <summary>
/// The auto-organize screen: the selected folder's own profile — when it runs (Auto* in
/// MainViewModel.Auto.cs) and how it organizes: method, template, destination, copy/move, file
/// types, its own rules. Separate from the main screen's shared options.
/// </summary>
public partial class MainViewModel
{
    private static readonly string[] AutoScreenProperties =
    [
        nameof(AutoMethod), nameof(AutoTemplate), nameof(AutoDestinationFolder), nameof(AutoDestinationDisplay),
        nameof(AutoCopyMode), nameof(AutoSkipDuplicates), nameof(AutoUnmatched), nameof(AutoFolderName),
        nameof(AutoDateGranularity), nameof(AutoBatchSize), nameof(AutoUsesTemplate), nameof(AutoTemplateBadgeText),
        nameof(AutoShowDatePanel), nameof(AutoShowBatchPanel)
    ];

    private static readonly string[] AutoMethodDisplayProperties =
    [
        nameof(AutoUsesTemplate), nameof(AutoTemplateBadgeText), nameof(AutoShowDatePanel), nameof(AutoShowBatchPanel)
    ];

    /// <summary>Routing rules of the selected folder's auto-organize, in evaluation order.</summary>
    public ObservableCollection<RoutingRuleViewModel> AutoRules { get; } = [];

    /// <summary>File types of the selected folder's auto-organize.</summary>
    public ObservableCollection<AutoCategoryItem> AutoCategories { get; } = [];

    public IReadOnlyList<OrganizeMethod> AutoMethods { get; } = Enum.GetValues<OrganizeMethod>();

    public string AutoFolderName => _selectedFolder?.Name ?? "";

    /// <summary>
    /// The folder's method. With a template in force the method would do nothing, so picking one asks to
    /// clear the template first (like the main screen); declined, the pick is undone.
    /// </summary>
    public OrganizeMethod AutoMethod
    {
        get => _autoProfile.Method;
        set
        {
            if (_selectedFolder == null || value == _autoProfile.Method && !AutoUsesTemplate) return;
            if (AutoUsesTemplate)
            {
                if (!_dialogs.Confirm(Strings.Get("Method.ClearTemplateTitle"),
                        Strings.Format("Method.ClearTemplate", _autoProfile.Template.Trim(), Strings.Get($"Method.{value}"))))
                {
                    // The combo box goes back to the stored method. Raised later: a change notification
                    // during the combo box's own source update is often ignored
                    _ = _dispatcher.InvokeAsync(() => OnPropertyChanged(nameof(AutoMethod)));
                    return;
                }
                AutoTemplate = "";
            }
            if (SetAutoValue(_autoProfile.Method, value, (p, v) => p.Method = v))
                RaiseAutoMethodDisplay();
        }
    }

    /// <summary>Subfolder template; with tokens it decides instead of the method.</summary>
    public string AutoTemplate
    {
        get => _autoProfile.Template;
        set
        {
            if (SetAutoValue(_autoProfile.Template, value ?? "", (p, v) => p.Template = v))
                RaiseAutoMethodDisplay();
        }
    }

    public bool AutoUsesTemplate => _autoProfile.Template.Contains('#');

    /// <summary>"By template #ext · …": the template decides instead of the method.</summary>
    public string AutoTemplateBadgeText => Strings.Format("Method.TemplateActive", _autoProfile.Template.Trim());

    public bool AutoShowDatePanel => !AutoUsesTemplate && AutoMethod is OrganizeMethod.ByDate or OrganizeMethod.ByDateTaken;

    public bool AutoShowBatchPanel => !AutoUsesTemplate && AutoMethod == OrganizeMethod.Batch;

    public IReadOnlyList<DateGranularity> AutoDateGranularities { get; } = Enum.GetValues<DateGranularity>();

    public IReadOnlyList<int> AutoBatchSizes => FolderProfile.BatchSizes;

    public DateGranularity AutoDateGranularity
    {
        get => _autoProfile.DateGranularity;
        set => SetAutoValue(_autoProfile.DateGranularity, value, (p, v) => p.DateGranularity = v);
    }

    /// <summary>Files per folder for the Batch method: one of <see cref="FolderProfile.BatchSizes"/>.</summary>
    public int AutoBatchSize
    {
        get => _autoProfile.BatchSize;
        set
        {
            if (FolderProfile.BatchSizes.Contains(value))
                SetAutoValue(_autoProfile.BatchSize, value, (p, v) => p.BatchSize = v);
        }
    }

    private void RaiseAutoMethodDisplay()
    {
        foreach (var name in AutoMethodDisplayProperties)
            OnPropertyChanged(name);
    }

    public string? AutoDestinationFolder
    {
        get => _autoProfile.DestinationFolder;
        set
        {
            if (!SetAutoValue(_autoProfile.DestinationFolder, string.IsNullOrWhiteSpace(value) ? null : value,
                    (p, v) => p.DestinationFolder = v)) return;
            OnPropertyChanged(nameof(AutoDestinationDisplay));
            RaiseAutoWarnings();
        }
    }

    /// <summary>The destination's name, or "the folder itself" without one.</summary>
    public string AutoDestinationDisplay =>
        string.IsNullOrEmpty(AutoDestinationFolder) ? Strings.Get("AutoScreen.SameFolder")
            : Path.GetFileName(Path.TrimEndingDirectorySeparator(AutoDestinationFolder)) is { Length: > 0 } name
                ? name : AutoDestinationFolder;

    public bool AutoCopyMode
    {
        get => _autoProfile.CopyMode;
        set => SetAutoValue(_autoProfile.CopyMode, value, (p, v) => p.CopyMode = v);
    }

    public bool AutoSkipDuplicates
    {
        get => _autoProfile.SkipDuplicates;
        set => SetAutoValue(_autoProfile.SkipDuplicates, value, (p, v) => p.SkipDuplicates = v);
    }

    public UnmatchedFilesMode AutoUnmatched
    {
        get => _autoProfile.Unmatched;
        set => SetAutoValue(_autoProfile.Unmatched, value, (p, v) => p.Unmatched = v);
    }

    private RelayCommand? _selectAutoDestinationCommand;
    public ICommand SelectAutoDestinationCommand => _selectAutoDestinationCommand ??= new RelayCommand(_ =>
    {
        if (_selectedFolder != null && _dialogs.PickFolder(Strings.Get("Dialog.SelectDestination")) is { } path)
            AutoDestinationFolder = path;
    });

    private RelayCommand? _clearAutoDestinationCommand;
    public ICommand ClearAutoDestinationCommand => _clearAutoDestinationCommand ??=
        new RelayCommand(_ => AutoDestinationFolder = null);

    private RelayCommand? _addAutoRuleCommand;
    public ICommand AddAutoRuleCommand => _addAutoRuleCommand ??= new RelayCommand(_ =>
    {
        if (_selectedFolder == null) return;
        var model = new RoutingRule
        {
            Conditions = [new FilterRule { Field = RuleField.Extension, Operator = RuleOperator.Is }]
        };
        _autoProfile.Rules.Add(model);
        AutoRules.Add(CreateRuleViewModel(model, OnAutoRulesChanged));
        OnAutoRulesChanged();
    });

    /// <summary>The UI should show the auto-organize screen (its window belongs to the UI layer).</summary>
    public event Action? AutoScreenRequested;

    private RelayCommand? _openAutoScreenCommand;
    /// <summary>Opens the auto-organize screen; with a folder, that folder is selected there.</summary>
    public ICommand OpenAutoScreenCommand => _openAutoScreenCommand ??= new RelayCommand(p =>
    {
        if (p is FolderViewModel folder)
            SelectFolder(folder);
        else if (_selectedFolder == null && Folders.FirstOrDefault(f => f.Profile.Auto.Enabled) is { } auto)
            SelectFolder(auto);
        AutoScreenRequested?.Invoke();
    });

    private RelayCommand? _addAutoFolderCommand;
    /// <summary>Adds a folder for auto-organize (not checked on the main screen) and selects it.</summary>
    public ICommand AddAutoFolderCommand => _addAutoFolderCommand ??= new RelayCommand(_ =>
    {
        if (IsOrganizing) return;
        var path = _dialogs.PickFolder(Strings.Get("Dialog.SelectSource"));
        if (path == null) return;
        var folder = Folders.FirstOrDefault(f => PathKey.Equal(f.FullPath, path));
        if (folder == null)
        {
            folder = CreateFolderViewModel(FolderProfile.CreateDefault(path));
            Folders.Insert(0, folder);
            SaveSettingsInBackground();
        }
        SelectFolder(folder);
    });

    /// <summary>Shows the selected folder's auto profile on the auto screen.</summary>
    private void RebuildAutoScreen()
    {
        foreach (var rule in AutoRules)
            rule.Changed -= OnAutoRulesChanged;
        AutoRules.Clear();
        AutoCategories.Clear();
        if (_selectedFolder != null)
        {
            foreach (var model in _autoProfile.Rules)
                AutoRules.Add(CreateRuleViewModel(model, OnAutoRulesChanged));
            // Without filters every type is taken: show them all ticked
            foreach (var category in Categories)
                AutoCategories.Add(new AutoCategoryItem(category.Name,
                    !_autoProfile.ApplyFilters || !_autoProfile.DisabledCategories.Contains(category.Name),
                    OnAutoCategoryChanged));
        }
        foreach (var name in AutoScreenProperties)
            OnPropertyChanged(name);
    }

    private void OnAutoCategoryChanged(AutoCategoryItem item)
    {
        if (_selectedFolder == null) return;
        var profile = _autoProfile;
        if (!profile.ApplyFilters)
        {
            // Filters were off (everything taken): turning them on keeps every other type ticked
            profile.DisabledCategories.Clear();
            profile.ApplyFilters = true;
        }
        profile.DisabledCategories.RemoveAll(n => n == item.Key);
        if (!item.IsSelected)
            profile.DisabledCategories.Add(item.Key);
        OnAutoProfileEdited();
    }

    private void OnAutoRulesChanged()
    {
        OnAutoProfileEdited();
        RaiseAutoWarnings();
    }

    /// <summary>An edit of the selected folder's auto profile: pending runs wait, saved once quiet.</summary>
    private void OnAutoProfileEdited()
    {
        if (_selectedFolder == null || _isShutDown) return;
        _engine.Defer(_autoProfile.FullPath);
        _ = SaveProfileAfterQuietAsync(++_profileSaveVersion);
    }

    /// <summary>The rule list a rule view model belongs to: the main screen's or the auto screen's.</summary>
    private ObservableCollection<RoutingRuleViewModel>? RuleListOf(RoutingRuleViewModel rule) =>
        Rules.Contains(rule) ? Rules : AutoRules.Contains(rule) ? AutoRules : null;
}
