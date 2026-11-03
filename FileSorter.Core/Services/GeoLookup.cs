using System.IO.Compression;
using System.Text;

namespace FileSorter.Services;

/// <param name="CountryCode">ISO 3166-1 alpha-2, null if the country has none (e.g. disputed areas).</param>
/// <param name="City">Nearest city within <see cref="GeoLookup.MaxCityKm"/>, null if none.</param>
public sealed record GeoPlace(string? CountryCode, string? Country, string? CountryRu, string? City);

/// <summary>
/// Offline reverse geocoding for photo GPS coordinates: the country whose borders contain the
/// point (Natural Earth 1:50m), else the country of the nearest city (points just off the coast),
/// and the nearest city (GeoNames, places of 5000+ people). Larger cities reach further: a point
/// in a big city's outskirts belongs to it rather than to a smaller town that is a bit closer.
/// The data (≈1.7 MB, embedded, built by tools/geodata/build_geodata.py) loads on first use.
/// </summary>
public static class GeoLookup
{
    public const double MaxCityKm = 50;

    private sealed class Country
    {
        public required string? Code;
        public required string Name;
        public required string NameRu;
        public required float[][] Rings; // lon, lat, lon, lat, …
        public float MinLon, MinLat, MaxLon, MaxLat;
    }

    private readonly record struct City(string Name, float Lat, float Lon, double RadiusKm, string? Code);

    private sealed record Data(Country[] Countries, Dictionary<string, Country> ByCode, City[] Cities,
        Dictionary<int, List<int>> Grid);

    private static readonly Lazy<Data> _data = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The place at the coordinates; null when neither a country nor a city is found.</summary>
    public static GeoPlace? Find(double lat, double lon)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
            return null;
        var data = _data.Value;

        var city = NearestCity(data, lat, lon);
        var country = data.Countries.FirstOrDefault(c => Contains(c, lat, lon));
        if (country == null && city is { Code: { } code })
            data.ByCode.TryGetValue(code, out country);

        if (country == null && city == null) return null;
        return new GeoPlace(country?.Code, country?.Name, country?.NameRu, city?.Name);
    }

    private static bool Contains(Country c, double lat, double lon)
    {
        if (lon < c.MinLon || lon > c.MaxLon || lat < c.MinLat || lat > c.MaxLat) return false;
        bool inside = false; // even-odd over all rings, so holes (lakes, enclaves) work too
        foreach (var ring in c.Rings)
        {
            for (int i = 0, j = ring.Length - 2; i < ring.Length; j = i, i += 2)
            {
                double xi = ring[i], yi = ring[i + 1], xj = ring[j], yj = ring[j + 1];
                if ((yi > lat) != (yj > lat) && lon < (xj - xi) * (lat - yi) / (yj - yi) + xi)
                    inside = !inside;
            }
        }
        return inside;
    }

    private static City? NearestCity(Data data, double lat, double lon)
    {
        const double kmPerDegree = 111.2;
        var cos = Math.Max(Math.Cos(lat * Math.PI / 180), 0.01);
        int latSpan = (int)Math.Ceiling(MaxCityKm / kmPerDegree);
        int lonSpan = Math.Min(180, (int)Math.Ceiling(MaxCityKm / (kmPerDegree * cos)));
        int cellLat = (int)Math.Floor(lat), cellLon = (int)Math.Floor(lon);

        City? best = null;
        double bestScore = double.MaxValue;
        for (int dy = -latSpan; dy <= latSpan; dy++)
        {
            for (int dx = -lonSpan; dx <= lonSpan; dx++)
            {
                var cellX = ((cellLon + dx + 180) % 360 + 360) % 360 - 180; // wraps at the antimeridian
                if (!data.Grid.TryGetValue(Cell(cellLat + dy, cellX), out var list)) continue;
                foreach (var index in list)
                {
                    var city = data.Cities[index];
                    var dLon = Math.Abs(city.Lon - lon);
                    if (dLon > 180) dLon = 360 - dLon;
                    var km = kmPerDegree * Math.Sqrt(Math.Pow(city.Lat - lat, 2) + Math.Pow(dLon * cos, 2));
                    if (km > MaxCityKm) continue;
                    var score = km - city.RadiusKm; // distance to the city's edge, roughly
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = city;
                    }
                }
            }
        }
        return best;
    }

    private static int Cell(int lat, int lon) => lat * 360 + lon;

    private static Data Load()
    {
        var countries = new List<Country>();
        using (var r = Open("countries.bin.gz"))
        {
            for (int n = r.ReadInt32(), i = 0; i < n; i++)
            {
                var code = ReadCode(r);
                var name = r.ReadString();
                var nameRu = r.ReadString();
                var rings = new float[r.ReadInt32()][];
                for (int k = 0; k < rings.Length; k++)
                {
                    var ring = rings[k] = new float[r.ReadInt32() * 2];
                    for (int p = 0; p < ring.Length; p++) ring[p] = r.ReadSingle();
                }
                var c = new Country { Code = code, Name = name, NameRu = nameRu, Rings = rings,
                    MinLon = float.MaxValue, MinLat = float.MaxValue, MaxLon = float.MinValue, MaxLat = float.MinValue };
                foreach (var ring in rings)
                {
                    for (int p = 0; p < ring.Length; p += 2)
                    {
                        c.MinLon = Math.Min(c.MinLon, ring[p]); c.MaxLon = Math.Max(c.MaxLon, ring[p]);
                        c.MinLat = Math.Min(c.MinLat, ring[p + 1]); c.MaxLat = Math.Max(c.MaxLat, ring[p + 1]);
                    }
                }
                countries.Add(c);
            }
        }

        var byCode = new Dictionary<string, Country>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in countries)
            if (c.Code != null) byCode.TryAdd(c.Code, c);

        City[] cities;
        var grid = new Dictionary<int, List<int>>();
        using (var r = Open("cities.bin.gz"))
        {
            cities = new City[r.ReadInt32()];
            for (int i = 0; i < cities.Length; i++)
            {
                var name = r.ReadString();
                float lat = r.ReadSingle(), lon = r.ReadSingle();
                var population = r.ReadUInt32();
                // ~18 km for a 12M city, ~5 km for 1M, at least 1 km
                var radius = Math.Clamp(0.005 * Math.Sqrt(population), 1, 25);
                cities[i] = new City(name, lat, lon, radius, ReadCode(r));
                var key = Cell((int)Math.Floor(lat), (int)Math.Floor(lon));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = [];
                list.Add(i);
            }
        }
        return new Data([.. countries], byCode, cities, grid);
    }

    private static string? ReadCode(BinaryReader r)
    {
        var code = Encoding.ASCII.GetString(r.ReadBytes(2));
        return code == "--" ? null : code;
    }

    private static BinaryReader Open(string name)
    {
        var stream = typeof(GeoLookup).Assembly.GetManifestResourceStream("FileSorter.Geo." + name)
                     ?? throw new InvalidOperationException($"Embedded resource {name} is missing");
        return new BinaryReader(new GZipStream(stream, CompressionMode.Decompress), Encoding.UTF8);
    }
}
