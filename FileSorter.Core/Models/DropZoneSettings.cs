namespace FileSorter.Models;

/// <summary>The floating drop target: shown or not, its folder (profile), position and lock.</summary>
public class DropZoneSettings
{
    public bool Enabled { get; set; }
    /// <summary>Folder whose profile organizes dropped files; null or unknown = the first folder.</summary>
    public string? FolderPath { get; set; }
    /// <summary>Window position in device-independent pixels; null = default corner.</summary>
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Locked { get; set; }
}
