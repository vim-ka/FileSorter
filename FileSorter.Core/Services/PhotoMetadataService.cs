using FileSorter.Models;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Iptc;
using MetadataExtractor.Formats.Xmp;

namespace FileSorter.Services;

/// <summary>What a photo says about itself; empty values when it doesn't.</summary>
public sealed record PhotoMetadata(DateTime? DateTaken, string? Camera, double? Latitude, double? Longitude,
    IReadOnlyList<string> Keywords)
{
    public static readonly PhotoMetadata Empty = new(null, null, null, null, []);
}

/// <summary>
/// Photo metadata in one read of the file: date taken, camera (EXIF Make/Model), GPS position and
/// keywords (XPKeywords, IPTC, XMP dc:subject). Read lazily — only when a rule or template needs
/// it, never while scanning. The place (country/city) is looked up from the position on demand.
/// </summary>
public static class PhotoMetadataService
{
    private static readonly HashSet<string> ExifExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".tiff", ".tif", ".heic", ".heif", ".webp",
        ".cr2", ".cr3", ".nef", ".arw", ".dng", ".orf", ".rw2", ".raf"
    };

    private const string DublinCore = "http://purl.org/dc/elements/1.1/";

    public static bool IsExifSupported(string path) =>
        ExifExtensions.Contains(Path.GetExtension(path));

    /// <summary>Reads the file's metadata once (if its format can have it) into the item.</summary>
    public static void EnsureLoaded(FileItem file)
    {
        if (file.MetadataLoaded) return;
        var meta = IsExifSupported(file.FullPath) ? Read(file.FullPath) : PhotoMetadata.Empty;
        file.DateTaken = meta.DateTaken;
        file.Camera = meta.Camera;
        file.Latitude = meta.Latitude;
        file.Longitude = meta.Longitude;
        file.Keywords = meta.Keywords;
        file.MetadataLoaded = true;
    }

    /// <summary>Country and city where the photo was taken; null without GPS (loads metadata if needed).</summary>
    public static GeoPlace? Place(FileItem file)
    {
        if (file.PlaceResolved) return file.Place;
        EnsureLoaded(file);
        file.Place = file is { Latitude: { } lat, Longitude: { } lon } ? GeoLookup.Find(lat, lon) : null;
        file.PlaceResolved = true;
        return file.Place;
    }

    /// <summary>Template value of <c>#camera</c>; fallbacks in the folder language.</summary>
    public static string CameraText(FileItem file, string language)
    {
        EnsureLoaded(file);
        return file.Camera ?? FolderNames.UnknownCamera(language);
    }

    /// <summary>Template value of <c>#country</c>: the Russian name for Russian folder names.</summary>
    public static string CountryText(FileItem file, string language)
    {
        var place = Place(file);
        if (file.Latitude == null) return FolderNames.NoLocation(language);
        if (language == Localization.Strings.Russian && place?.CountryRu is { Length: > 0 } ru) return ru;
        return place?.Country ?? FolderNames.UnknownCountry(language);
    }

    /// <summary>Template value of <c>#city</c> (GeoNames names, not translated).</summary>
    public static string CityText(FileItem file, string language)
    {
        var place = Place(file);
        return file.Latitude == null ? FolderNames.NoLocation(language) : place?.City ?? FolderNames.UnknownCity(language);
    }

    public static PhotoMetadata Read(string path)
    {
        try
        {
            var directories = ImageMetadataReader.ReadMetadata(path);
            var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();

            DateTime? taken = null;
            var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
            if (subIfd != null && subIfd.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var dt))
                taken = dt;
            else if (ifd0 != null && ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out dt))
                taken = dt;

            var camera = CameraName(ifd0?.GetString(ExifDirectoryBase.TagMake), ifd0?.GetString(ExifDirectoryBase.TagModel));

            double? lat = null, lon = null;
            var location = directories.OfType<GpsDirectory>().FirstOrDefault()?.GetGeoLocation();
            if (location is { } l && !(l.Latitude == 0 && l.Longitude == 0)) // 0,0 is what broken GPS writes
            {
                lat = l.Latitude;
                lon = l.Longitude;
            }

            return new PhotoMetadata(taken, camera, lat, lon, Keywords(directories, ifd0));
        }
        catch
        {
            return PhotoMetadata.Empty;
        }
    }

    /// <summary>"Make Model", or just the model when it already names the maker ("NIKON D750").</summary>
    public static string? CameraName(string? make, string? model)
    {
        make = make?.Trim().TrimEnd('\0');
        model = model?.Trim().TrimEnd('\0');
        if (string.IsNullOrEmpty(make)) return string.IsNullOrEmpty(model) ? null : model;
        if (string.IsNullOrEmpty(model)) return make;
        var brand = make.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return model.StartsWith(brand, StringComparison.OrdinalIgnoreCase) ? model : $"{make} {model}";
    }

    private static List<string> Keywords(IReadOnlyList<MetadataExtractor.Directory> directories, ExifIfd0Directory? ifd0)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? value)
        {
            var keyword = value?.Trim().TrimEnd('\0').Trim();
            if (!string.IsNullOrEmpty(keyword) && seen.Add(keyword)) result.Add(keyword);
        }

        // Windows "Tags" (XPKeywords): UTF-16, separated by ';'
        if (ifd0?.GetDescription(ExifDirectoryBase.TagWinKeywords) is { } win)
            foreach (var k in win.Split(';')) Add(k);

        foreach (var iptc in directories.OfType<IptcDirectory>())
            if (iptc.GetStringArray(IptcDirectory.TagKeywords) is { } keywords)
                foreach (var k in keywords) Add(k);

        foreach (var xmp in directories.OfType<XmpDirectory>())
        {
            var meta = xmp.XmpMeta;
            if (meta == null || !meta.DoesPropertyExist(DublinCore, "subject")) continue;
            for (int i = 1, n = meta.CountArrayItems(DublinCore, "subject"); i <= n; i++)
                Add(meta.GetArrayItem(DublinCore, "subject", i)?.Value);
        }
        return result;
    }
}
