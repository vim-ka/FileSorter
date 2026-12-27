using FileSorter.Localization;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using FileSorter.Platform;
using FileSorter.Services;
using FileSorter.ViewModels;
using FileSorter.Views;

namespace FileSorter;

public partial class App : Application
{
    private const string TrayHintTitle = "FileSorter";

    private MainViewModel? _viewModel;
    private TrayIcon? _tray;
    private ToastNotificationService? _toasts;
    private DropZoneWindow? _dropZone;
    private SendToShortcut? _sendTo;
    /// <summary>Explorer's context menu starts one launch per selected item: merged into one drop.</summary>
    private DropBatcher? _drops;
    private static SettingsWindow? _settingsWindow;
    private static AutoOrganizeWindow? _autoWindow;
    private bool _ownsInstance;

    /// <summary>The old window is being closed by <see cref="SwitchTheme"/>: not a user close.</summary>
    internal static bool IsSwitchingTheme { get; private set; }

    /// <summary><see cref="ExitApplication"/> is running: windows close for real.</summary>
    internal bool IsExiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains(UninstallCleanupArgument, StringComparer.OrdinalIgnoreCase))
        {
            RemoveSystemEntries();
            Shutdown();
            return;
        }

        // A second launch asks the running copy to show its window and quits; a drop ("Send to",
        // --drop) is handed over instead, without bringing the window up
        var drop = DropCommand.TryParse(e.Args);
        if (!SingleInstance.TryAcquire(() => Dispatcher.InvokeAsync(ShowMainWindow), activateExisting: drop == null))
        {
            if (drop != null)
                CommandPipe.TrySend(e.Args, TimeSpan.FromSeconds(10));
            Shutdown();
            return;
        }
        _ownsInstance = true;
        _drops = new DropBatcher(TimeSpan.FromMilliseconds(700), OrganizeDropAsync);
        CommandPipe.Listen(args => Dispatcher.InvokeAsync(() => OnCommand(args)));

        // The window may be hidden in the tray or not created yet; exits go through ExitApplication
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var settings = SettingsService.Load();
        Strings.SetLanguage(settings.Language); // before any window or view model text is made
        ApplyTheme(settings.IsDarkTheme);

        var autostart = new RegistryAutostartService();
        autostart.RefreshCommandIfEnabled();
        _toasts = new ToastNotificationService(Dispatcher, ShowMainWindow);
        var sendTo = _sendTo = new SendToShortcut();
        sendTo.RefreshIfEnabled();

        _viewModel = new MainViewModel(
            new WpfUiDispatcher(Dispatcher),
            new WpfDialogService(),
            new ThumbnailLoader(Dispatcher),
            new WpfThemeService(),
            _toasts,
            autostart,
            sendTo);

        _tray = new TrayIcon();
        _tray.OpenRequested += ShowMainWindow;
        _tray.AutoOrganizeRequested += () => _viewModel.OpenAutoScreenCommand.Execute(null);
        _tray.PauseAllToggled += () => _viewModel.TogglePauseAllCommand.Execute(null);
        _tray.DropZoneToggled += () => _viewModel.DropZoneEnabled = !_viewModel.DropZoneEnabled;
        _tray.DropZoneShown = _viewModel.DropZoneEnabled;
        _tray.ExitRequested += ExitApplication;
        _tray.Visible = _viewModel.KeepRunningInBackground;
        _tray.PausedAll = _viewModel.PauseAll;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.LanguageChanged += OnLanguageChanged;
        _viewModel.AutoScreenRequested += () => ShowAutoOrganize();

        // Autostart (--tray) or a click on a toast from an earlier run: stay in the tray when there
        // is something to run in the background; otherwise a tray-less start would be invisible
        var background = e.Args.Contains(RegistryAutostartService.TrayArgument, StringComparer.OrdinalIgnoreCase)
                         || ToastNotificationService.WasProcessToastActivated();
        UpdateDropZone();
        if (drop != null)
            _drops.Add(drop); // started for a drop: no window unless nothing else keeps it running
        else if (!(background && _viewModel.KeepRunningInBackground))
            ShowMainWindow();
    }

    /// <summary>Run by the uninstaller (the program is closed by then): undoes what the app registered.</summary>
    internal const string UninstallCleanupArgument = "--uninstall-cleanup";

    /// <summary>
    /// Removes the autostart entry, "Send to" and context menu entries and the toast registration.
    /// Settings and history in %LocalAppData%\FileSorter are the user's and stay.
    /// </summary>
    private static void RemoveSystemEntries()
    {
        new RegistryAutostartService().SetEnabled(false);
        new SendToShortcut().SetEnabled(false);
        try
        {
            Microsoft.Toolkit.Uwp.Notifications.ToastNotificationManagerCompat.Uninstall();
        }
        catch (Exception)
        {
            // Nothing registered, or it can't be removed: harmless leftovers
        }
    }

    /// <summary>A command line handed over by a later launch (on the UI thread).</summary>
    private void OnCommand(string[] args)
    {
        if (IsExiting || _viewModel == null) return;
        if (DropCommand.TryParse(args) is { } drop)
            _drops?.Add(drop);
        else
            ShowMainWindow();
    }

    private async Task OrganizeDropAsync(DropCommand drop)
    {
        if (_viewModel == null) return;
        try
        {
            await _viewModel.DropAsync(drop.Paths, drop.ProfilePath);
        }
        catch (Exception)
        {
            // Reported through history and notifications; never crash on a drop
        }
        // Nothing keeps the program in the tray: don't leave it running invisibly
        if (!IsExiting && !_viewModel.KeepRunningInBackground && MainWindow is not { IsVisible: true })
            ShowMainWindow();
    }

    /// <summary>New UI language: windows are recreated (texts are read when XAML loads), the tray menu relabeled.</summary>
    private void OnLanguageChanged()
    {
        _tray?.ApplyTexts();
        _sendTo?.RefreshIfEnabled(); // Explorer menu labels
        if (_dropZone != null)
        {
            _dropZone.Close();
            UpdateDropZone();
        }
        if (MainWindow is MainWindow { IsVisible: true })
            RecreateMainWindow();
    }

    /// <summary>Shows or closes the floating drop target to match the setting.</summary>
    private void UpdateDropZone()
    {
        if (_viewModel == null) return;
        if (_viewModel.DropZoneEnabled && !IsExiting)
        {
            if (_dropZone != null) return;
            _dropZone = new DropZoneWindow(_viewModel);
            _dropZone.Closed += (_, _) => _dropZone = null;
            _dropZone.Show();
        }
        else
        {
            _dropZone?.Close();
        }
    }

    /// <summary>Shows and activates the main window, creating it on the first call after a tray start.</summary>
    public void ShowMainWindow()
    {
        if (IsExiting || _viewModel == null) return;
        if (MainWindow is not MainWindow window)
        {
            window = new MainWindow { DataContext = _viewModel };
            MainWindow = window;
        }

        window.Show();
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>Opens the settings window over the main window, or brings it forward if it is open.</summary>
    public static void ShowSettings(Point? location = null)
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }
        var owner = Current.MainWindow;
        var window = new SettingsWindow { DataContext = owner?.DataContext, Owner = owner };
        if (location is { } at)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = at.X;
            window.Top = at.Y;
        }
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_settingsWindow, window)) _settingsWindow = null;
        };
        _settingsWindow = window;
        window.Show();
    }

    /// <summary>Opens the auto-organize window over the main window (shown first), or brings it forward.</summary>
    public static void ShowAutoOrganize(Point? location = null)
    {
        // Owned by the main window: hidden or minimized with it, so that one comes back first
        if (Current is App app)
            app.ShowMainWindow();
        if (_autoWindow != null)
        {
            if (_autoWindow.WindowState == WindowState.Minimized)
                _autoWindow.WindowState = WindowState.Normal;
            _autoWindow.Show();
            _autoWindow.Activate();
            return;
        }
        var owner = Current.MainWindow;
        var window = new AutoOrganizeWindow { DataContext = owner?.DataContext, Owner = owner };
        if (location is { } at)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = at.X;
            window.Top = at.Y;
        }
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_autoWindow, window)) _autoWindow = null;
        };
        _autoWindow = window;
        window.Show();
    }

    /// <summary>The window was closed into the tray: says so once.</summary>
    internal void OnHiddenToTray()
    {
        if (_viewModel == null || _viewModel.TrayHintShown) return;
        _tray?.ShowHint(TrayHintTitle, Strings.Get("Tray.Hint"));
        _viewModel.TrayHintShown = true;
    }

    /// <summary>Really exits: stops auto-organize and saves settings, removes the tray icon, closes windows.</summary>
    public void ExitApplication()
    {
        if (IsExiting) return;
        IsExiting = true;
        CommandPipe.Stop();
        _viewModel?.Shutdown();
        _tray?.Dispose();
        _tray = null;
        Shutdown();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_viewModel == null || _tray == null) return;
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.KeepRunningInBackground):
                _tray.Visible = _viewModel.KeepRunningInBackground;
                // No tray icon left to bring a hidden window back: show it
                if (!_viewModel.KeepRunningInBackground && MainWindow is not { IsVisible: true })
                    ShowMainWindow();
                break;
            case nameof(MainViewModel.PauseAll):
                _tray.PausedAll = _viewModel.PauseAll;
                break;
            case nameof(MainViewModel.DropZoneEnabled):
                _tray.DropZoneShown = _viewModel.DropZoneEnabled;
                UpdateDropZone();
                break;
        }
    }

    /// <summary>Logoff/shutdown: windows must close instead of hiding into the tray.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!e.Cancel)
            IsExiting = true;
    }

    /// <summary>
    /// Saves settings and stops auto-organize once, when the app really exits — not when the window
    /// is recreated for a theme switch (the view model lives on).
    /// </summary>
    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Shutdown();
        _tray?.Dispose();
        _tray = null;
        _toasts?.Dispose();
        if (_ownsInstance)
        {
            CommandPipe.Stop();
            SingleInstance.Release();
        }
        base.OnExit(e);
    }

    public static void ApplyTheme(bool isDark)
    {
        var themePath = isDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";
        var dict = new ResourceDictionary { Source = new Uri(themePath, UriKind.Relative) };
        Current.Resources.MergedDictionaries.Clear();
        Current.Resources.MergedDictionaries.Add(dict);
    }

    public static void SwitchTheme(bool isDark)
    {
        ApplyTheme(isDark);
        RecreateMainWindow();
    }

    /// <summary>
    /// Replaces the main window by a new one with the same view model, place and layout. An open
    /// settings window is reopened at its place; when the switch comes from that window, the
    /// windows are replaced after its input event finishes.
    /// </summary>
    private static void RecreateMainWindow()
    {
        if (_settingsWindow == null && _autoWindow == null)
        {
            RecreateMainWindowNow();
            return;
        }
        var settingsAt = _settingsWindow is { } settings ? new Point(settings.Left, settings.Top) : (Point?)null;
        var autoAt = _autoWindow is { } auto ? new Point(auto.Left, auto.Top) : (Point?)null;
        Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _settingsWindow?.Close();
            _autoWindow?.Close();
            RecreateMainWindowNow();
            if (autoAt is { } a) ShowAutoOrganize(a);
            if (settingsAt is { } s) ShowSettings(s);
        });
    }

    private static void RecreateMainWindowNow()
    {
        var oldWindow = Current.MainWindow;
        var newWindow = new MainWindow { DataContext = oldWindow?.DataContext };
        if (oldWindow != null)
            CopyPlacement(oldWindow, newWindow);
        if (oldWindow is MainWindow oldMain)
            newWindow.CopyLayoutFrom(oldMain);
        Current.MainWindow = newWindow;
        newWindow.Show();
        IsSwitchingTheme = true;
        try
        {
            oldWindow?.Close();
        }
        finally
        {
            IsSwitchingTheme = false;
        }
    }

    /// <summary>
    /// The recreated window must keep the old one's size, position and maximized state —
    /// otherwise it opens at the default XAML size, centered.
    /// </summary>
    private static void CopyPlacement(Window from, Window to)
    {
        // RestoreBounds holds the normal-state rectangle while maximized/minimized
        var bounds = from.WindowState == WindowState.Normal
            ? new Rect(from.Left, from.Top, from.ActualWidth, from.ActualHeight)
            : from.RestoreBounds;

        to.WindowStartupLocation = WindowStartupLocation.Manual;
        if (!bounds.IsEmpty)
        {
            to.Left = bounds.Left;
            to.Top = bounds.Top;
            to.Width = bounds.Width;
            to.Height = bounds.Height;
        }

        // Set before Show so it maximizes on the monitor given by Left/Top, without a visible resize
        to.WindowState = from.WindowState == WindowState.Minimized ? WindowState.Normal : from.WindowState;
    }
}
