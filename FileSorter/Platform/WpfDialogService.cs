using FileSorter.Abstractions;
using FileSorter.Views;
using Microsoft.Win32;

namespace FileSorter.Platform;

public sealed class WpfDialogService : IDialogService
{
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public void ShowError(string title, string message) => MessageDialog.ShowError(title, message);

    public bool Confirm(string title, string message) => MessageDialog.Ask(title, message);
}
