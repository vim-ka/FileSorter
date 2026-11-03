using FileSorter.Localization;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FileSorter.Models;
using FileSorter.ViewModels;

namespace FileSorter.Views;

/// <summary>
/// The floating drop target: files and folders dropped on it are organized with the drop folder's
/// profile (<see cref="MainViewModel.DropAsync"/>). Drag it to move (unless locked); right click
/// for the folder, lock, hide and open. Framed in the folder's color.
/// </summary>
public partial class DropZoneWindow : Window
{
    private const double EdgeMargin = 16;
    private readonly MainViewModel _vm;

    public DropZoneWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        PlaceOnScreen();

        _vm.PropertyChanged += OnViewModelChanged;
        foreach (var folder in _vm.Folders) folder.PropertyChanged += OnFolderChanged;
        _vm.Folders.CollectionChanged += OnFoldersChanged;

        DragEnter += OnDragEnter;
        DragOver += OnDragEnter;
        DragLeave += (_, _) => DragTint.Opacity = 0;
        Drop += OnDrop;
        MouseLeftButtonDown += OnMouseDown;
        LocationChanged += (_, _) => { if (IsLoaded) _vm.SaveDropZonePosition(Left, Top); };
        ContextMenuOpening += (_, _) => ContextMenu = BuildMenu();
        ContextMenu = BuildMenu();
        Refresh();
    }

    /// <summary>The saved position if it is still on a screen, else the bottom right corner.</summary>
    private void PlaceOnScreen()
    {
        var area = SystemParameters.WorkArea;
        double left = area.Right - Width - EdgeMargin, top = area.Bottom - Height - EdgeMargin;
        if (_vm.DropZoneLeft is { } l && _vm.DropZoneTop is { } t
            && l >= SystemParameters.VirtualScreenLeft && t >= SystemParameters.VirtualScreenTop
            && l + Width <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
            && t + Height <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        {
            left = l;
            top = t;
        }
        Left = left;
        Top = top;
    }

    private void Refresh()
    {
        var folder = _vm.DropFolder;
        var color = folder?.Color is { } c ? Color.FromRgb(c.R, c.G, c.B) : Colors.Gray;
        var brush = new SolidColorBrush(color);
        Frame.BorderBrush = brush;
        Glyph.Foreground = brush;
        Progress.Foreground = brush;
        DragTint.Background = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B));
        FolderName.Text = folder?.Name ?? Strings.Get("Drop.NoFolder");
        ToolTip = folder == null
            ? Strings.Get("Drop.AddFolderFirst")
            : Strings.Format("Drop.Tip", folder.Name)
              + (string.IsNullOrEmpty(folder.Profile.DestinationFolder) ? "" : Strings.Format("Drop.TipInto", folder.Profile.DestinationFolder))
              + "\n" + Strings.Get("Drop.TipMenu");
        Progress.Visibility = _vm.IsDropRunning ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = _vm.DropProgress;
        Cursor = _vm.DropZoneLocked ? Cursors.Arrow : Cursors.SizeAll;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.DropFolder) or nameof(MainViewModel.IsDropRunning)
            or nameof(MainViewModel.DropProgress) or nameof(MainViewModel.DropZoneLocked))
            Refresh();
    }

    private void OnFolderChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _vm.DropFolder) && e.PropertyName is nameof(FolderViewModel.Color))
            Refresh();
    }

    private void OnFoldersChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        foreach (FolderViewModel f in e.OldItems ?? Array.Empty<FolderViewModel>()) f.PropertyChanged -= OnFolderChanged;
        foreach (FolderViewModel f in e.NewItems ?? Array.Empty<FolderViewModel>()) f.PropertyChanged += OnFolderChanged;
        Refresh();
    }

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        var files = e.Data.GetDataPresent(DataFormats.FileDrop);
        // Always "copy" to the source: we move the files ourselves, and a source told "move" may
        // delete its originals — including files the profile leaves in place
        e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
        DragTint.Opacity = files ? 1 : 0;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        DragTint.Opacity = 0;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            _ = _vm.DropAsync(paths); // reports through a notification
        e.Handled = true;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            (Application.Current as App)?.ShowMainWindow();
            return;
        }
        if (!_vm.DropZoneLocked && e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        if (_vm.Folders.Count == 0)
            menu.Items.Add(new MenuItem { Header = Strings.Get("Drop.MenuNoFolders"), IsEnabled = false });
        foreach (var folder in _vm.Folders)
        {
            var item = new MenuItem
            {
                Header = folder.Name,
                ToolTip = folder.FullPath,
                IsCheckable = true,
                IsChecked = folder.IsDropFolder,
                Icon = new System.Windows.Shapes.Ellipse
                {
                    Width = 9, Height = 9,
                    Fill = new SolidColorBrush(Color.FromRgb(folder.Color.R, folder.Color.G, folder.Color.B))
                }
            };
            item.Click += (_, _) => _vm.SelectDropFolderCommand.Execute(folder);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var lockItem = new MenuItem { Header = Strings.Get("Drop.MenuLock"), IsCheckable = true, IsChecked = _vm.DropZoneLocked };
        lockItem.Click += (_, _) => _vm.DropZoneLocked = !_vm.DropZoneLocked;
        menu.Items.Add(lockItem);
        var open = new MenuItem { Header = Strings.Get("Drop.MenuOpen") };
        open.Click += (_, _) => (Application.Current as App)?.ShowMainWindow();
        menu.Items.Add(open);
        var hide = new MenuItem { Header = Strings.Get("Drop.MenuHide") };
        hide.Click += (_, _) => _vm.DropZoneEnabled = false;
        menu.Items.Add(hide);
        return menu;
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.PropertyChanged -= OnViewModelChanged;
        _vm.Folders.CollectionChanged -= OnFoldersChanged;
        foreach (var folder in _vm.Folders) folder.PropertyChanged -= OnFolderChanged;
        base.OnClosed(e);
    }
}
