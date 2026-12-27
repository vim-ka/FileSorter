using System.Windows;
using System.Windows.Input;

namespace FileSorter.Views;

/// <summary>
/// The auto-organize screen: folders on the left, the selected folder's own auto-organize settings
/// (when, how, rules, destination) on the right. Bound to the <see cref="ViewModels.MainViewModel"/>;
/// recreated with the main window on a theme or language switch.
/// </summary>
public partial class AutoOrganizeWindow : Window
{
    public AutoOrganizeWindow()
    {
        InitializeComponent();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
