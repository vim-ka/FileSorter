using FileSorter.Models;

namespace FileSorter.Services;

/// <summary>Turns dropped paths into files: files as they are, folders by their contents.</summary>
public static class DroppedFiles
{
    /// <summary>
    /// Files of the dropped paths, each once; a folder gives its files (all levels only with
    /// <paramref name="includeSubfolders"/>), skipping its <c>_duplicates</c> folder. Missing or
    /// unreadable paths are skipped. Reads the disk — call off the UI thread.
    /// </summary>
    public static List<FileItem> Collect(IEnumerable<string> paths, bool includeSubfolders)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<FileItem>();

        void Add(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || !seen.Add(PathKey.Normalize(info.FullName))) return;
                result.Add(new FileItem
                {
                    FullPath = info.FullName,
                    Size = info.Length,
                    DateModified = info.LastWriteTime,
                    DateCreated = info.CreationTime
                });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                                          or NotSupportedException)
            {
                // Unreadable — leave it
            }
        }

        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string path;
            try { path = Path.GetFullPath(raw.Trim().Trim('"')); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { continue; }

            if (File.Exists(path))
            {
                Add(path);
                continue;
            }
            if (!Directory.Exists(path)) continue;

            var duplicates = PathKey.Normalize(Path.Combine(path, FileOrganizerService.DuplicatesFolderName));
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = includeSubfolders,
                IgnoreInaccessible = true,
                AttributesToSkip = 0
            };
            try
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", options))
                    if (!PathKey.IsUnder(file, duplicates))
                        Add(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The folder went away while reading it
            }
        }
        return result;
    }
}
