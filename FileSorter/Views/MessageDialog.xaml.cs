using System.Windows;
using System.Windows.Input;
using FileSorter.Localization;

namespace FileSorter.Views;

/// <summary>
/// A message box in the app's theme: a yes/no question (<see cref="Ask"/>) or an error with OK
/// (<see cref="ShowError"/>). Esc and the close button mean "No".
/// </summary>
public partial class MessageDialog : Window
{
    private MessageDialog(string title, string message, bool isQuestion)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        IconText.Text = isQuestion ? "" : ""; // Unknown (?) / Error
        if (!isQuestion)
            IconText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");

        YesButton.Content = Strings.Get(isQuestion ? "Dialog.Yes" : "Dialog.Ok");
        NoButton.Content = Strings.Get("Dialog.No");
        NoButton.Visibility = isQuestion ? Visibility.Visible : Visibility.Collapsed;
        if (!isQuestion)
            YesButton.IsCancel = true;

        // The safe answer is the default one: Enter on a question means "No"
        Loaded += (_, _) => (isQuestion ? NoButton : YesButton).Focus();
    }

    /// <summary>Asks a yes/no question over the main window; true = yes.</summary>
    public static bool Ask(string title, string message) =>
        ShowModal(new MessageDialog(title, message, isQuestion: true));

    public static void ShowError(string title, string message) =>
        ShowModal(new MessageDialog(title, message, isQuestion: false));

    private static bool ShowModal(MessageDialog dialog)
    {
        dialog.Owner = VisibleOwner();
        if (dialog.Owner == null)
        {
            // In the tray: centered and on the taskbar, so it can't get lost
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.ShowInTaskbar = true;
        }
        return dialog.ShowDialog() == true;
    }

    /// <summary>The active window (main or settings) if one is shown; none while the app sits in the tray.</summary>
    private static Window? VisibleOwner()
    {
        var app = Application.Current;
        var active = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w is not MessageDialog);
        return active ?? (app.MainWindow is { IsVisible: true } main ? main : null);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void YesButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
