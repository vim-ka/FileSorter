using FileSorter.Localization;
using System.Drawing;
using System.Windows.Forms;

namespace FileSorter.Platform;

/// <summary>
/// The notification-area icon: "Open", "Auto-organize…", "Pause all"/"Resume", "Drop zone", "Exit"; double click opens. Create and
/// use it on the UI thread — its events are raised there.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _dropZoneItem;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _autoItem;
    private readonly ToolStripMenuItem _exitItem;
    private bool _pausedAll;

    public event Action? OpenRequested;
    public event Action? AutoOrganizeRequested;
    public event Action? PauseAllToggled;
    public event Action? DropZoneToggled;
    public event Action? ExitRequested;

    public TrayIcon()
    {
        _icon = LoadIcon();

        var menu = new ContextMenuStrip();
        _openItem = new ToolStripMenuItem("", null, (_, _) => OpenRequested?.Invoke());
        _openItem.Font = new Font(_openItem.Font, System.Drawing.FontStyle.Bold); // the double-click action
        _pauseItem = new ToolStripMenuItem("", null, (_, _) => PauseAllToggled?.Invoke());
        _autoItem = new ToolStripMenuItem("", null, (_, _) => AutoOrganizeRequested?.Invoke());
        menu.Items.Add(_openItem);
        menu.Items.Add(_autoItem);
        menu.Items.Add(_pauseItem);
        _dropZoneItem = new ToolStripMenuItem("", null, (_, _) => DropZoneToggled?.Invoke());
        menu.Items.Add(_dropZoneItem);
        menu.Items.Add(new ToolStripSeparator());
        _exitItem = new ToolStripMenuItem("", null, (_, _) => ExitRequested?.Invoke());
        menu.Items.Add(_exitItem);
        ApplyTexts();

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "FileSorter",
            ContextMenuStrip = menu,
            Visible = false
        };
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                OpenRequested?.Invoke();
        };
    }

    public bool Visible
    {
        get => _notifyIcon.Visible;
        set => _notifyIcon.Visible = value;
    }

    /// <summary>All auto-organize is paused: the menu offers "Resume" instead of "Pause all".</summary>
    public bool PausedAll
    {
        get => _pausedAll;
        set
        {
            _pausedAll = value;
            _pauseItem.Text = Strings.Get(value ? "Tray.Resume" : "Tray.PauseAll");
        }
    }

    /// <summary>Menu texts in the current UI language (again after a language switch).</summary>
    public void ApplyTexts()
    {
        _openItem.Text = Strings.Get("Tray.Open");
        _autoItem.Text = Strings.Get("Tray.AutoOrganize");
        _pauseItem.Text = Strings.Get(_pausedAll ? "Tray.Resume" : "Tray.PauseAll");
        _dropZoneItem.Text = Strings.Get("Tray.DropZone");
        _exitItem.Text = Strings.Get("Tray.Exit");
    }

    /// <summary>The drop zone is shown: its menu item is checked.</summary>
    public bool DropZoneShown
    {
        get => _dropZoneItem.Checked;
        set => _dropZoneItem.Checked = value;
    }

    /// <summary>A balloon next to the icon; shown only while the icon is visible.</summary>
    public void ShowHint(string title, string text)
    {
        if (_notifyIcon.Visible)
            _notifyIcon.ShowBalloonTip(5000, title, text, ToolTipIcon.Info);
    }

    public void Dispose()
    {
        // Hiding first removes the icon at once instead of leaving a ghost until the mouse passes over it
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon.Dispose();
    }

    private static Icon LoadIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
        if (resource == null)
            return (Icon)SystemIcons.Application.Clone();
        using var stream = resource.Stream;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }
}
