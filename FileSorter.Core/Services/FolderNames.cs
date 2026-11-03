using FileSorter.Localization;

namespace FileSorter.Services;

/// <summary>
/// Names of the folders FileSorter creates, in the language of the folder's profile
/// (<see cref="Models.FolderProfile.FolderLanguage"/>), so switching the UI language never splits
/// already organized folders. Category keys stay English (filters, settings).
/// </summary>
public static class FolderNames
{
    public static string Category(string categoryKey, string language)
    {
        var name = Strings.GetIn(language, $"Folder.{categoryKey}");
        return name == $"Folder.{categoryKey}" ? categoryKey : name;
    }

    public static string NoExtension(string language) => Strings.GetIn(language, "Folder.NoExtension");
    public static string UnknownDate(string language) => Strings.GetIn(language, "Folder.UnknownDate");
    public static string NoLocation(string language) => Strings.GetIn(language, "Folder.NoLocation");
    public static string UnknownCountry(string language) => Strings.GetIn(language, "Folder.UnknownCountry");
    public static string UnknownCity(string language) => Strings.GetIn(language, "Folder.UnknownCity");
    public static string UnknownCamera(string language) => Strings.GetIn(language, "Folder.UnknownCamera");

    /// <summary>BySize groups: "Tiny (&lt; 1 KB)" … "Huge (&gt; 1 GB)".</summary>
    public static string SizeGroup(long size, string language) => Strings.GetIn(language, $"Folder.Size{SizeBucket(size)}");

    /// <summary><c>#size</c>: "Tiny" … "Huge".</summary>
    public static string SizeKey(long size, string language) => Strings.GetIn(language, $"Folder.SizeKey{SizeBucket(size)}");

    private static string SizeBucket(long size) => size switch
    {
        < 1024 => "Tiny",
        < 1024 * 1024 => "Small",
        < 10 * 1024 * 1024 => "Medium",
        < 100 * 1024 * 1024 => "Large",
        < 1024L * 1024 * 1024 => "VeryLarge",
        _ => "Huge"
    };
}
