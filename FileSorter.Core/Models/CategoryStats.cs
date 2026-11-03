namespace FileSorter.Models;

public class CategoryStats
{
    /// <summary>Shown name: the folder name (in the folder's language) or a group name.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>The file category (English key) of a ByType entry, for the legend's filter toggle; null otherwise.</summary>
    public string? CategoryKey { get; set; }
    public int Count { get; set; }
    public RgbColor Color { get; set; }
    public double Percentage { get; set; }
    public double StartAngle { get; set; }
    public double SweepAngle { get; set; }
    public bool IsSelected { get; set; } = true;
    /// <summary>Top-level preview groups this entry stands for: its own name, or every small group of the "+N more" entry.</summary>
    public IReadOnlyList<string> GroupNames { get; set; } = [];
    /// <summary>The "+N more" entry summing the groups the chart has no room for.</summary>
    public bool IsRest { get; set; }
}
