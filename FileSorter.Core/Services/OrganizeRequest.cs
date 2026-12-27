using FileSorter.Models;

namespace FileSorter.Services;

/// <summary>
/// Everything one organize run (or preview) needs, copied from a <see cref="FolderProfile"/>
/// so it can be used safely on a background thread.
/// </summary>
public sealed record OrganizeRequest(
    string SourceFolder,
    string? DestinationFolder,
    OrganizeMethod Method,
    string? Template,
    string DateFormat,
    IReadOnlyList<FileCategory> Categories,
    IReadOnlySet<string>? AllowedCategories,
    IReadOnlyList<RoutingRuleSnapshot> Rules,
    UnmatchedFilesMode Unmatched,
    bool CopyMode,
    bool SkipDuplicates,
    int BatchSize = FolderProfile.DefaultBatchSize,
    string FolderLanguage = Localization.Strings.English)
{
    /// <summary>Where groups are created: the destination folder if set, else the source folder.</summary>
    public string TargetFolder => string.IsNullOrEmpty(DestinationFolder) ? SourceFolder : DestinationFolder;

    /// <summary>
    /// Snapshots the profile on the UI thread: the profile's lists (disabled categories, rules)
    /// are copied, so later profile edits don't affect the request. The <see cref="FileCategory"/>
    /// objects themselves are shared, not cloned; only their names and extensions are read.
    /// </summary>
    /// <summary>
    /// The shared options of the main screen (or of drops) applied to one folder: the folder is the
    /// source, everything else comes from <paramref name="shared"/>.
    /// </summary>
    public static OrganizeRequest ForFolder(FolderProfile shared, string folder, IReadOnlyList<FileCategory> categories) =>
        FromProfile(shared, categories) with { SourceFolder = folder };

    public static OrganizeRequest FromProfile(FolderProfile p, IReadOnlyList<FileCategory> categories)
    {
        var rules = p.Rules.Select(r => r.Snapshot()).OfType<RoutingRuleSnapshot>().ToList();
        return new(
        p.FullPath,
        string.IsNullOrEmpty(p.DestinationFolder) ? null : p.DestinationFolder,
        p.Method,
        string.IsNullOrWhiteSpace(p.Template) ? null : p.Template,
        GetDateFormat(p.DateGranularity),
        categories.ToList(),
        p.ApplyFilters
            ? categories.Select(c => c.Name).Where(n => !p.DisabledCategories.Contains(n)).ToHashSet()
            : null,
        rules,
        // "Leave in place" is for files no rule took: with no active rule (none, all turned off or
        // incomplete) it would leave every file, so everything is organized normally
        rules.Count == 0 ? UnmatchedFilesMode.OrganizeNormally : p.Unmatched,
        p.CopyMode,
        p.SkipDuplicates,
        p.BatchSize,
        p.FolderLanguage ?? Localization.Strings.English);
    }

    public static string GetDateFormat(DateGranularity granularity) => granularity switch
    {
        DateGranularity.Year => "yyyy",
        DateGranularity.Month => "yyyy-MM",
        DateGranularity.Day => "yyyy-MM-dd",
        _ => "yyyy-MM"
    };
}

/// <summary>One destination folder of a plan and the files going there.</summary>
/// <param name="FolderPath">Absolute folder path.</param>
/// <param name="DisplaySegments">Path relative to the target folder, split into folders;
/// a single full path for folders outside the target.</param>
/// <param name="NewNames">Files renamed on the way (rule file-name templates), by file; null when none.</param>
public sealed record PlannedGroup(string FolderPath, IReadOnlyList<string> DisplaySegments, IReadOnlyList<FileItem> Files,
    IReadOnlyDictionary<FileItem, string>? NewNames = null)
{
    /// <summary>The file's name in this folder: its new name, or its own.</summary>
    public string TargetName(FileItem file) =>
        NewNames != null && NewNames.TryGetValue(file, out var name) ? name : file.FileName;
}
