using FileSorter.Models;

namespace FileSorter.Services;

public class AppSettings
{
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;
    /// <summary>
    /// The main screen's options (method/template, filters, rules, destination, copy/move…),
    /// applied to every checked folder, to drops and to nothing else. Its path is unused. Since v3;
    /// before, each folder had its own and the main screen edited the selected one.
    /// </summary>
    public FolderProfile? Manual { get; set; }
    /// <summary>The folder list; each profile now only drives that folder's auto-organize.</summary>
    public List<FolderProfile> Folders { get; set; } = [];
    public bool IsDarkTheme { get; set; } = true;
    public FileViewMode SelectedViewMode { get; set; } = FileViewMode.Tree;
    public bool StartWithWindows { get; set; }
    public bool PauseAll { get; set; }
    public bool TrayHintShown { get; set; }
    public DropZoneSettings DropZone { get; set; } = new();
    /// <summary>UI language ("en", "ru"); null follows the Windows language.</summary>
    public string? Language { get; set; }

    public FolderProfile? FindProfile(string path) =>
        Folders.FirstOrDefault(f => PathKey.Equal(f.FullPath, path));
}

public class RecentFolderDto
{
    public string FullPath { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int FileCount { get; set; }
}

/// <summary>Shape of settings.json before per-folder profiles (v1): one global set of options.</summary>
internal sealed class LegacyAppSettings
{
    public List<RecentFolderDto> RecentFolders { get; set; } = [];
    public string? DestinationFolder { get; set; }
    public bool IsDarkTheme { get; set; } = true;
    public bool IncludeSubfolders { get; set; } = true;
    public bool CopyMode { get; set; }
    public bool ApplyFilters { get; set; } = true;
    public bool SkipDuplicates { get; set; }
    public OrganizeMethod SelectedMethod { get; set; } = OrganizeMethod.ByType;
    public FileViewMode SelectedViewMode { get; set; } = FileViewMode.Tree;
    public string? DestinationSubfolderPattern { get; set; }
    public DateGranularity SelectedDateGranularity { get; set; } = DateGranularity.Month;
}

internal sealed class SettingsVersionProbe
{
    public int? Version { get; set; }
}

public static class SettingsService
{
    private const string SettingsFile = "settings.json";

    public static AppSettings Load()
    {
        var probe = JsonFileStore.Load<SettingsVersionProbe>(SettingsFile);
        if (probe == null)
            return new AppSettings();

        AppSettings settings;
        if (probe.Version is >= 2)
        {
            settings = JsonFileStore.Load<AppSettings>(SettingsFile) ?? new AppSettings();
            if (settings.Manual == null && probe.Version == 2)
                settings.Manual = SharedFromFolders(settings.Folders ?? []);
        }
        else
        {
            var legacy = JsonFileStore.Load<LegacyAppSettings>(SettingsFile);
            settings = legacy == null ? new AppSettings() : Migrate(legacy);
        }

        Normalize(settings);
        return settings;
    }

    private const int WriteAttempts = 5;
    private const int RetryDelayMs = 50;

    /// <summary>Serializes writes; internal so tests can force a write order (re-entrant on the holding thread).</summary>
    internal static readonly object WriteLock = new();
    private static long _lastQueued;
    private static long _lastWritten;

    /// <summary>Writes the settings now, on the calling thread.</summary>
    public static void Save(AppSettings settings)
    {
        var (path, json, seq) = Prepare(settings);
        Write(path, json, seq);
    }

    /// <summary>
    /// Serializes on the calling thread (the settings may change right after) and writes on a
    /// background thread. A write never replaces the file with an older state than one already
    /// written, so saves completing out of order are harmless.
    /// </summary>
    public static Task SaveInBackground(AppSettings settings)
    {
        var (path, json, seq) = Prepare(settings);
        return Task.Run(() => Write(path, json, seq));
    }

    private static (string Path, string Json, long Seq) Prepare(AppSettings settings) =>
        (JsonFileStore.PathOf(SettingsFile), JsonFileStore.Serialize(settings), Interlocked.Increment(ref _lastQueued));

    private static void Write(string path, string json, long seq)
    {
        lock (WriteLock)
        {
            if (seq <= _lastWritten) return;
            // A failed replace (file briefly open elsewhere) is retried; only a state that really
            // reached the disk may make older pending saves obsolete.
            for (var attempt = 0; attempt < WriteAttempts; attempt++)
            {
                if (JsonFileStore.WriteText(path, json))
                {
                    _lastWritten = seq;
                    return;
                }
                Thread.Sleep(RetryDelayMs);
            }
        }
    }

    private static AppSettings Migrate(LegacyAppSettings legacy)
    {
        var settings = new AppSettings
        {
            IsDarkTheme = legacy.IsDarkTheme,
            SelectedViewMode = legacy.SelectedViewMode
        };

        FolderProfile FromLegacy(string path)
        {
            var profile = FolderProfile.CreateDefault(path);
            profile.FolderLanguage = null; // its folders were made in English
            profile.Method = legacy.SelectedMethod;
            profile.Template = legacy.DestinationSubfolderPattern ?? "";
            profile.DateGranularity = legacy.SelectedDateGranularity;
            profile.ApplyFilters = legacy.ApplyFilters;
            profile.DestinationFolder = legacy.DestinationFolder;
            profile.CopyMode = legacy.CopyMode;
            profile.IncludeSubfolders = legacy.IncludeSubfolders;
            profile.SkipDuplicates = legacy.SkipDuplicates;
            return profile;
        }

        settings.Manual = FromLegacy("");
        foreach (var recent in legacy.RecentFolders)
        {
            if (string.IsNullOrWhiteSpace(recent.FullPath) || settings.FindProfile(recent.FullPath) != null)
                continue;

            var profile = FromLegacy(recent.FullPath);
            if (!string.IsNullOrEmpty(recent.Name))
                profile.Name = recent.Name;
            profile.FileCount = recent.FileCount;
            settings.Folders.Add(profile);
        }

        return settings;
    }

    /// <summary>
    /// v2 → v3: the main screen's shared options start as the first folder's, with the rules of all
    /// folders joined in list order (an identical rule once); "unmatched files" comes from the first
    /// folder with rules. The folders keep their own profiles for auto-organize.
    /// </summary>
    internal static FolderProfile? SharedFromFolders(IReadOnlyList<FolderProfile> folders)
    {
        var first = folders.FirstOrDefault(f => f != null && !string.IsNullOrWhiteSpace(f.FullPath));
        if (first == null) return null;
        var shared = first.Clone();
        shared.FullPath = "";
        shared.Name = "";
        shared.FileCount = 0;
        shared.Auto = new AutoOrganizeSettings();
        shared.Rules = [];
        var seen = new HashSet<string>();
        var modeTaken = false;
        foreach (var folder in folders)
        {
            if (folder?.Rules is not { Count: > 0 } rules) continue;
            if (!modeTaken)
            {
                shared.Unmatched = folder.Unmatched;
                modeTaken = true;
            }
            foreach (var rule in rules.Where(r => r != null))
            {
                if (seen.Add(JsonFileStore.Serialize(rule)))
                    shared.Rules.Add(JsonFileStore.Deserialize<RoutingRule>(JsonFileStore.Serialize(rule))!);
            }
        }
        return shared;
    }

    /// <summary>Replaces undefined enum values (hand-edited or newer files) with defaults.</summary>
    private static void Normalize(AppSettings settings)
    {
        settings.Version = AppSettings.CurrentVersion;
        settings.SelectedViewMode = ValidOrDefault(settings.SelectedViewMode, FileViewMode.Tree);
        settings.Folders = DistinctValidFolders(settings.Folders ?? []);
        settings.Manual ??= SharedFromFolders(settings.Folders) ?? FolderProfile.CreateDefault("");
        settings.Manual.FullPath = "";

        foreach (var p in settings.Folders.Append(settings.Manual))
        {
            if (string.IsNullOrEmpty(p.Name))
                p.Name = FolderProfile.CreateDefault(p.FullPath).Name;
            p.Method = ValidOrDefault(p.Method, OrganizeMethod.ByType);
            p.DateGranularity = ValidOrDefault(p.DateGranularity, DateGranularity.Month);
            if (!FolderProfile.BatchSizes.Contains(p.BatchSize))
                p.BatchSize = FolderProfile.DefaultBatchSize;
            p.Unmatched = ValidOrDefault(p.Unmatched, UnmatchedFilesMode.OrganizeNormally);
            p.Template ??= "";
            p.DisabledCategories ??= [];
            p.Rules ??= [];
            p.Auto ??= new AutoOrganizeSettings();
            p.Auto.ScheduleUnit = ValidOrDefault(p.Auto.ScheduleUnit, ScheduleUnit.Hours);
            foreach (var rule in p.Rules)
            {
                rule.Conditions ??= [];
                foreach (var c in rule.Conditions)
                {
                    c.Field = ValidOrDefault(c.Field, RuleField.Name);
                    c.Operator = ValidOrDefault(c.Operator, RuleOperator.Contains);
                }
            }
        }
    }

    /// <summary>Drops profiles without a usable path and keeps the first profile of each path.</summary>
    private static List<FolderProfile> DistinctValidFolders(List<FolderProfile> folders)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<FolderProfile>();
        foreach (var p in folders)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.FullPath)) continue;
            string key;
            try { key = PathKey.Normalize(p.FullPath); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            if (seen.Add(key))
                result.Add(p);
        }
        return result;
    }

    private static T ValidOrDefault<T>(T value, T fallback) where T : struct, Enum =>
        Enum.IsDefined(value) ? value : fallback;
}
