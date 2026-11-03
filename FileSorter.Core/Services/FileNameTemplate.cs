using System.Globalization;
using System.Text;
using FileSorter.Models;

namespace FileSorter.Services;

/// <summary>
/// File-name templates of routing rules (rename while organizing). The template gives the name
/// without extension; the file keeps its own extension. Tokens: <c>#name</c> (original name),
/// <c>#date</c> (modified, yyyy-MM-dd), <c>#datetaken</c> (EXIF date taken, else modified),
/// <c>#n</c> (counter within the target folder, 001, 002, …), <c>#folder</c> (the folder the file
/// is in), <c>#type</c>, <c>#ext</c>, <c>#year</c>, <c>#month</c>, photo tags <c>#camera</c>,
/// <c>#country</c>, <c>#city</c>.
/// </summary>
public static class FileNameTemplate
{
    private const string CounterToken = "#n";
    /// <summary>Stands for the counter while the rest of the template is expanded (no file name contains it).</summary>
    private const char CounterMark = '\0';

    /// <summary>Whether the template numbers files (<c>#n</c>; <c>#name</c> doesn't count).</summary>
    public static bool UsesCounter(string template) =>
        template.Replace("#name", "", StringComparison.Ordinal).Contains(CounterToken, StringComparison.Ordinal);

    /// <summary>
    /// The template with every token but <c>#n</c> filled in and characters not allowed in file
    /// names replaced by <c>_</c>; <c>#n</c> stays as <see cref="CounterMark"/>. Empty when nothing
    /// usable is left (the file then keeps its name). May read EXIF (<c>#datetaken</c>).
    /// </summary>
    internal static string Expand(string template, FileItem file, IReadOnlyList<FileCategory> categories,
        string language = Localization.Strings.English)
    {
        var name = Path.GetFileNameWithoutExtension(file.FullPath);
        var result = new StringBuilder(template);
        // Longer tokens first: #name before #n, #datetaken before #date
        result.Replace("#name", "\u0001");
        result.Replace(CounterToken, CounterMark.ToString());
        if (template.Contains("#datetaken", StringComparison.Ordinal))
        {
            PhotoMetadataService.EnsureLoaded(file);
            result.Replace("#datetaken", (file.DateTaken ?? file.DateModified).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        result.Replace("#date", file.DateModified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (template.Contains("#camera", StringComparison.Ordinal))
            result.Replace("#camera", PhotoMetadataService.CameraText(file, language));
        if (template.Contains("#country", StringComparison.Ordinal))
            result.Replace("#country", PhotoMetadataService.CountryText(file, language));
        if (template.Contains("#city", StringComparison.Ordinal))
            result.Replace("#city", PhotoMetadataService.CityText(file, language));
        result.Replace("#folder", Path.GetFileName(Path.GetDirectoryName(file.FullPath)) ?? "");
        result.Replace("#type", FolderNames.Category(FileCategoryService.GetCategoryName(file.Extension, categories), language));
        result.Replace("#ext", file.Extension.TrimStart('.'));
        result.Replace("#year", file.DateModified.Year.ToString(CultureInfo.InvariantCulture));
        result.Replace("#month", file.DateModified.ToString("MM", CultureInfo.InvariantCulture));
        result.Replace("\u0001", name);

        var invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < result.Length; i++)
            if (result[i] != CounterMark && Array.IndexOf(invalid, result[i]) >= 0)
                result[i] = '_';

        // Windows drops trailing dots and spaces from names
        return result.ToString().Trim().TrimEnd('.', ' ');
    }

    /// <summary>
    /// New names (with the original extension) for the files of one target folder: files with a
    /// template are renamed, the rest keep their names. Files already in <paramref name="folderPath"/>
    /// are never renamed (re-running must not rename them again). A taken name gets " (2)", " (3)", …;
    /// <c>#n</c> takes the lowest number whose name is free, in natural order of the original names.
    /// Only changed names are returned. Reads the folder's file names and maybe EXIF — off the UI thread.
    /// </summary>
    public static IReadOnlyDictionary<FileItem, string> Assign(string folderPath, IReadOnlyList<FileItem> files,
        Func<FileItem, string?> templateOf, IReadOnlyList<FileCategory> categories,
        string language = Localization.Strings.English)
    {
        var renames = new Dictionary<FileItem, string>(ReferenceEqualityComparer.Instance);
        var toRename = files
            .Where(f => !string.IsNullOrWhiteSpace(templateOf(f))
                        && !PathKey.Equal(Path.GetDirectoryName(f.FullPath) ?? "", folderPath))
            .ToList();
        if (toRename.Count == 0) return renames;

        // Names in use: files already there, and files arriving under their own names
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Directory.Exists(folderPath))
                foreach (var path in Directory.EnumerateFiles(folderPath))
                    taken.Add(Path.GetFileName(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Unreadable folder: the move itself will still avoid overwriting
        }
        var renamed = toRename.ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var file in files)
            if (!renamed.Contains(file))
                taken.Add(file.FileName);

        // Next number to try per expanded pattern, so numbering a big folder stays linear
        var nextNumber = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in toRename.OrderBy(f => f.FileName, NaturalComparer.Instance))
        {
            var pattern = Expand(templateOf(file)!, file, categories, language);
            if (pattern.Length == 0) continue;
            var ext = Path.GetExtension(file.FullPath);

            string name;
            if (pattern.Contains(CounterMark))
            {
                var key = pattern + ext;
                var n = nextNumber.GetValueOrDefault(key, 1);
                while (taken.Contains(name = pattern.Replace(CounterMark.ToString(), n.ToString("D3", CultureInfo.InvariantCulture)) + ext))
                    n++;
                nextNumber[key] = n + 1;
            }
            else
            {
                name = pattern + ext;
                for (int i = 2; taken.Contains(name); i++)
                    name = $"{pattern} ({i}){ext}";
            }

            taken.Add(name);
            if (!string.Equals(name, file.FileName, StringComparison.Ordinal))
                renames[file] = name;
        }
        return renames;
    }
}
