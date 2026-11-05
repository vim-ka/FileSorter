namespace FileSorter.Abstractions;

public interface IDialogService
{
    /// <summary>Returns the selected folder path, or null if cancelled.</summary>
    string? PickFolder(string title);

    void ShowError(string title, string message);

    /// <summary>A yes/no question; true = yes.</summary>
    bool Confirm(string title, string message);
}
