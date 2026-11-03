using FileSorter.Models;

namespace FileSorter.ViewModels;

public enum AutoStatus
{
    Off,
    On,
    Paused
}

/// <summary>A row of the managed folder list; wraps the folder's persisted profile.</summary>
public class FolderViewModel : ObservableObject
{
    private bool _isChecked;
    private bool _isSelected;
    private AutoStatus _autoStatus;
    private RgbColor _color;
    private bool _isDropFolder;

    public FolderViewModel(FolderProfile profile)
    {
        Profile = profile;
    }

    public FolderProfile Profile { get; }

    public string Name => Profile.Name;
    public string FullPath => Profile.FullPath;

    public int FileCount
    {
        get => Profile.FileCount;
        set
        {
            if (Profile.FileCount == value) return;
            Profile.FileCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Marked for a multi-folder organize run.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }

    /// <summary>The folder whose profile is currently shown in the UI.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Tells folders apart (list dot, drop zone frame); set by list position.</summary>
    public RgbColor Color
    {
        get => _color;
        set => SetProperty(ref _color, value);
    }

    /// <summary>Files dropped on the drop zone are organized with this folder's profile.</summary>
    public bool IsDropFolder
    {
        get => _isDropFolder;
        set => SetProperty(ref _isDropFolder, value);
    }

    public AutoStatus AutoStatus
    {
        get => _autoStatus;
        private set => SetProperty(ref _autoStatus, value);
    }

    public void RefreshStatus(bool pauseAll)
    {
        var auto = Profile.Auto;
        AutoStatus = !auto.Enabled ? AutoStatus.Off
            : auto.IsPaused || pauseAll ? AutoStatus.Paused
            : AutoStatus.On;
    }
}
