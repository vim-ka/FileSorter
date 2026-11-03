using FileSorter.Services;

namespace FileSorter.Models;

public class FileItem
{
    public string FullPath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FullPath);
    public string Extension => Path.GetExtension(FullPath).ToLowerInvariant();
    public long Size { get; set; }
    public DateTime DateModified { get; set; }
    public DateTime DateCreated { get; set; }

    // Photo metadata — read lazily by PhotoMetadataService.EnsureLoaded, never while scanning
    public DateTime? DateTaken { get; set; }
    public string? Camera { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public IReadOnlyList<string> Keywords { get; set; } = [];

    private volatile bool _metadataLoaded;
    /// <summary>Photo metadata above has been read (set last, after the values).</summary>
    public bool MetadataLoaded { get => _metadataLoaded; set => _metadataLoaded = value; }

    /// <summary>Country/city of the GPS coordinates, see <see cref="PhotoMetadataService.Place"/>.</summary>
    internal GeoPlace? Place { get; set; }
    private volatile bool _placeResolved;
    internal bool PlaceResolved { get => _placeResolved; set => _placeResolved = value; }

    public string TargetFolder { get; set; } = string.Empty;
}
