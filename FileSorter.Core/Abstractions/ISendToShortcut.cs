namespace FileSorter.Abstractions;

/// <summary>An entry in the file manager's "Send to" menu that drops the chosen files on the drop zone.</summary>
public interface ISendToShortcut
{
    bool IsEnabled { get; }

    void SetEnabled(bool enabled);
}
