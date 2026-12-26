using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace FileSorter.Views;

/// <summary>
/// App-wide settings (language, theme, autostart, global pause, drop zone), bound to the
/// <see cref="ViewModels.MainViewModel"/>. Changes apply right away; recreated with the main window
/// on a theme or language switch.
/// </summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        VersionText.Text = $"FileSorter {AppVersion}";
    }

    /// <summary>The product version (<c>Version</c> in the csproj) without build metadata.</summary>
    private static string AppVersion
    {
        get
        {
            var info = typeof(SettingsWindow).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
