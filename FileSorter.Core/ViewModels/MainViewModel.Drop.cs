using FileSorter.Localization;
using System.Windows.Input;
using FileSorter.Abstractions;
using FileSorter.Models;
using FileSorter.Services;

namespace FileSorter.ViewModels;

/// <summary>
/// The drop zone: files dropped on it (or sent via "Send to" / <c>--drop</c>) are organized right
/// away with the main screen's options — rules, then method/template — as if they lay in the drop
/// folder: into the destination, or into the drop folder when there is none. Each drop is an
/// undoable run in history, reported by a notification.
/// </summary>
public partial class MainViewModel
{
    private readonly ISendToShortcut _sendTo;
    /// <summary>Drops run one after another.</summary>
    private readonly SemaphoreSlim _dropQueue = new(1, 1);
    private int _dropsRunning;
    private int _dropProgress;
    private FolderViewModel? _dropFolder;

    /// <summary>How often a drop retries a folder that is busy (auto-organize, organize, undo).</summary>
    internal static TimeSpan DropBusyRetry { get; set; } = TimeSpan.FromMilliseconds(200);

    private RelayCommand? _selectDropFolderCommand;
    /// <summary>Chooses the folder (parameter: <see cref="FolderViewModel"/>) whose profile organizes drops.</summary>
    public ICommand SelectDropFolderCommand => _selectDropFolderCommand ??= new RelayCommand(p =>
    {
        if (p is FolderViewModel f) DropFolder = f;
    });

    private RelayCommand? _toggleDropZoneCommand;
    public ICommand ToggleDropZoneCommand => _toggleDropZoneCommand ??= new RelayCommand(_ => DropZoneEnabled = !DropZoneEnabled);

    /// <summary>The floating drop target is shown (and the "Send to" entry exists).</summary>
    public bool DropZoneEnabled
    {
        get => _settings.DropZone.Enabled;
        set
        {
            if (_settings.DropZone.Enabled == value) return;
            _settings.DropZone.Enabled = value;
            try
            {
                _sendTo.SetEnabled(value);
            }
            catch (Exception)
            {
                // The zone works without the "Send to" entry
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(KeepRunningInBackground));
            SaveSettingsInBackground();
        }
    }

    /// <summary>The zone can't be dragged around.</summary>
    public bool DropZoneLocked
    {
        get => _settings.DropZone.Locked;
        set
        {
            if (_settings.DropZone.Locked == value) return;
            _settings.DropZone.Locked = value;
            OnPropertyChanged();
            SaveSettingsInBackground();
        }
    }

    public double? DropZoneLeft => _settings.DropZone.Left;
    public double? DropZoneTop => _settings.DropZone.Top;

    /// <summary>Remembers where the zone was moved to (device-independent pixels).</summary>
    public void SaveDropZonePosition(double left, double top)
    {
        if (!double.IsFinite(left) || !double.IsFinite(top)) return;
        if (_settings.DropZone.Left == left && _settings.DropZone.Top == top) return;
        _settings.DropZone.Left = left;
        _settings.DropZone.Top = top;
        SaveSettingsInBackground();
    }

    /// <summary>Folder whose profile organizes dropped files; the first folder unless another was chosen.</summary>
    public FolderViewModel? DropFolder
    {
        get => _dropFolder;
        set
        {
            if (value != null && !Folders.Contains(value)) return;
            _settings.DropZone.FolderPath = value?.FullPath;
            RefreshDropFolder();
            SaveSettingsInBackground();
        }
    }

    /// <summary>A drop is being organized (or waits for its folder).</summary>
    public bool IsDropRunning => _dropsRunning > 0;

    /// <summary>Progress of the running drop, 0–100.</summary>
    public int DropProgress
    {
        get => _dropProgress;
        private set => SetProperty(ref _dropProgress, value);
    }

    private void RefreshDropFolder()
    {
        var path = _settings.DropZone.FolderPath;
        var folder = (path == null ? null : Folders.FirstOrDefault(f => PathKey.Equal(f.FullPath, path)))
                     ?? Folders.FirstOrDefault();
        foreach (var f in Folders)
            f.IsDropFolder = ReferenceEquals(f, folder);
        if (ReferenceEquals(folder, _dropFolder)) return;
        _dropFolder = folder;
        OnPropertyChanged(nameof(DropFolder));
    }

    /// <summary>
    /// Organizes dropped files and folders with the main screen's options as if they lay in
    /// <paramref name="profilePath"/> (any folder) or in <see cref="DropFolder"/>. Waits while that
    /// folder is busy; drops run one at a time. Returns the recorded operation, or null when nothing
    /// was organized. Call on the UI thread.
    /// </summary>
    public async Task<OrganizeOperation?> DropAsync(IReadOnlyList<string> paths, string? profilePath = null)
    {
        if (_isShutDown) return null;

        // The options are snapshotted now: what was set when the files were dropped
        var folder = profilePath == null
            ? _dropFolder
            : Folders.FirstOrDefault(f => PathKey.Equal(f.FullPath, profilePath));
        if (profilePath == null && folder == null)
        {
            _notifications.ShowInfo(NotificationTitle, Strings.Get("Drop.NoFolders"));
            return null;
        }
        var folderPath = folder?.FullPath ?? profilePath!;
        var name = folder?.Name ?? FolderProfile.CreateDefault(folderPath).Name;
        var request = OrganizeRequest.ForFolder(_profile, folderPath, Categories.Select(c => c.Category).ToList());
        var includeSubfolders = _profile.IncludeSubfolders;

        _dropsRunning++;
        OnPropertyChanged(nameof(IsDropRunning));
        DropProgress = 0;
        OrganizeOperation? operation = null;
        try
        {
            await _dropQueue.WaitAsync();
            try
            {
                var files = await Task.Run(() => DroppedFiles.Collect(paths, includeSubfolders));
                if (files.Count == 0 || _isShutDown)
                {
                    if (!_isShutDown) _notifications.ShowInfo(NotificationTitle, Strings.Format("Drop.Nothing", name));
                    return null;
                }

                var source = request.SourceFolder;
                while (!_gate.TryEnter(source))
                {
                    if (_isShutDown) return null;
                    await Task.Delay(DropBusyRetry);
                }
                try
                {
                    var progress = new Progress<int>(p => DropProgress = p);
                    operation = await _organizer.OrganizeAsync(files, request, RunContext.NewDrop(), progress,
                        _organizeCts.Token);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Whatever was done before the failure is recorded in history
                }
                finally
                {
                    _gate.Exit(source);
                }
            }
            finally
            {
                _dropQueue.Release();
            }
        }
        finally
        {
            _dropsRunning--;
            OnPropertyChanged(nameof(IsDropRunning));
            DropProgress = 0;
        }

        if (_isShutDown) return operation;
        RefreshHistory();
        OnPropertyChanged(nameof(CanUndo));

        var count = operation?.Moves.Count(m => !m.WasDuplicate) ?? 0;
        if (operation == null || operation.Moves.Count == 0)
        {
            var failed = operation?.FailedFiles ?? 0;
            _notifications.ShowInfo(NotificationTitle,
                failed > 0 ? Strings.Format("Drop.Failed", name, Strings.Count(failed, "Files")) : Strings.Format("Drop.Nothing", name));
            return null;
        }

        var ops = new List<OrganizeOperation> { operation };
        _notifications.ShowAutoOrganized(NotificationTitle, AutoNotificationMessage(name, ops),
            () => _ = _dispatcher.InvokeAsync(() =>
            {
                if (_isShutDown) return;
                if (IsOrganizing)
                    PinStatus(Strings.Get("Status.AnotherRunning"));
                else
                    _ = UndoOperationsAsync(() => ops.Where(_organizer.CanUndoOperation).ToList());
            }));

        // The folder's view changes if files were dropped into it
        var shown = OrganizeTargets.FirstOrDefault(f => PathKey.Equal(f.FullPath, request.SourceFolder));
        if (shown != null && !IsOrganizing)
            _ = ScanFolderAsync(shown);
        return operation;
    }

    /// <summary>The zone is on but its "Send to" entry is gone (deleted, settings copied): recreate it.</summary>
    private void EnsureSendToEntry()
    {
        if (!_settings.DropZone.Enabled) return;
        try
        {
            if (!_sendTo.IsEnabled) _sendTo.SetEnabled(true);
        }
        catch (Exception)
        {
            // The zone works without it
        }
    }

    private sealed class NoSendTo : ISendToShortcut
    {
        public bool IsEnabled => false;
        public void SetEnabled(bool enabled) { }
    }
}
