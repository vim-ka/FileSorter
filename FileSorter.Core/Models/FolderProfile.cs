using FileSorter.Services;

namespace FileSorter.Models;

public class FolderProfile
{
    public string FullPath { get; set; } = "";
    public string Name { get; set; } = "";
    public int FileCount { get; set; }
    public OrganizeMethod Method { get; set; } = OrganizeMethod.ByType;
    public string Template { get; set; } = "";
    public DateGranularity DateGranularity { get; set; } = DateGranularity.Month;
    /// <summary>Files per folder for <see cref="OrganizeMethod.Batch"/>: one of <see cref="BatchSizes"/>.</summary>
    public int BatchSize { get; set; } = DefaultBatchSize;

    public const int DefaultBatchSize = 100;
    public static readonly IReadOnlyList<int> BatchSizes = [10, 100, 1000];
    public bool ApplyFilters { get; set; } = true;
    public List<string> DisabledCategories { get; set; } = [];
    public string? DestinationFolder { get; set; }
    public bool CopyMode { get; set; }
    public bool IncludeSubfolders { get; set; } = true;
    public bool SkipDuplicates { get; set; }
    public List<RoutingRule> Rules { get; set; } = [];
    public UnmatchedFilesMode Unmatched { get; set; } = UnmatchedFilesMode.OrganizeNormally;
    public AutoOrganizeSettings Auto { get; set; } = new();
    /// <summary>
    /// Language of the folder names FileSorter creates; set to the UI language when the folder is
    /// added. Null (profiles from before localization) means English, what those folders already use.
    /// </summary>
    public string? FolderLanguage { get; set; }

    /// <summary>A deep copy (through JSON: every persisted option, nothing shared).</summary>
    public FolderProfile Clone() => JsonFileStore.Deserialize<FolderProfile>(JsonFileStore.Serialize(this))!;

    public static FolderProfile CreateDefault(string fullPath)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(fullPath);
        var name = Path.GetFileName(trimmed);
        return new FolderProfile
        {
            FullPath = fullPath,
            Name = string.IsNullOrEmpty(name) ? fullPath : name,
            FolderLanguage = Localization.Strings.Language
        };
    }
}
