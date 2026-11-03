using FileSorter.Models;
using FileSorter.Services;

namespace FileSorter.Core.Tests;

/// <summary>Photo tags: camera, country/city from GPS, keywords — rule fields and template tokens.</summary>
public sealed class PhotoTagsTests : TempDataDirTest
{
    private readonly List<FileCategory> _categories = FileCategoryService.GetDefaultCategories();

    private string Source => Path.Combine(TempDir, "src");

    public PhotoTagsTests()
    {
        Directory.CreateDirectory(Source);
    }

    private FileItem Photo(string name, string? make = "Canon", string? model = "Canon EOS R5",
        double? lat = 48.8566, double? lon = 2.3522, string? xpKeywords = "beach;Family", string[]? xmp = null) =>
        TestData.ItemFromDisk(ExifJpeg.Write(Path.Combine(Source, name), make, model, lat, lon,
            new DateTime(2026, 7, 1, 10, 0, 0), xpKeywords, xmp));

    private OrganizeRequest Request(string? template = null, params RoutingRuleSnapshot[] rules) =>
        new(Source, Path.Combine(TempDir, "out"), OrganizeMethod.ByExtension, template, "yyyy-MM", _categories, null,
            rules, UnmatchedFilesMode.OrganizeNormally, false, false);

    private static bool Matches(RuleField field, RuleOperator op, string value, FileItem file) =>
        new FilterRuleSnapshot(field, op, value).Matches(file);

    // --- Reading ---------------------------------------------------------------------------

    [Fact]
    public void Read_CameraLocationKeywordsAndDate()
    {
        var file = Photo("a.jpg");

        PhotoMetadataService.EnsureLoaded(file);

        Assert.Equal("Canon EOS R5", file.Camera);
        Assert.Equal(48.8566, file.Latitude!.Value, 3);
        Assert.Equal(2.3522, file.Longitude!.Value, 3);
        Assert.Equal(["beach", "Family"], file.Keywords);
        Assert.Equal(new DateTime(2026, 7, 1, 10, 0, 0), file.DateTaken);
    }

    [Fact]
    public void Read_SouthWestCoordinates_AndXmpKeywordsMergedWithoutDuplicates()
    {
        var file = Photo("a.jpg", lat: -34.6037, lon: -58.3816, xpKeywords: "Beach", xmp: ["beach", "sunset"]);

        PhotoMetadataService.EnsureLoaded(file);

        Assert.Equal(-34.6037, file.Latitude!.Value, 3);
        Assert.Equal(-58.3816, file.Longitude!.Value, 3);
        Assert.Equal(["Beach", "sunset"], file.Keywords);
    }

    [Fact]
    public void Read_NotAPhoto_OrNoTags_LeavesThemEmpty()
    {
        var txt = TestData.ItemFromDisk(TestData.WriteFile(Source, "a.txt"));
        var bare = Photo("b.jpg", make: null, model: null, lat: null, lon: null, xpKeywords: null);

        PhotoMetadataService.EnsureLoaded(txt);
        PhotoMetadataService.EnsureLoaded(bare);

        foreach (var file in new[] { txt, bare })
        {
            Assert.Null(file.Camera);
            Assert.Null(file.Latitude);
            Assert.Empty(file.Keywords);
            Assert.Null(PhotoMetadataService.Place(file));
        }
    }

    [Theory]
    [InlineData("NIKON CORPORATION", "NIKON D750", "NIKON D750")]
    [InlineData("Apple", "iPhone 15 Pro", "Apple iPhone 15 Pro")]
    [InlineData("Canon", "Canon EOS R5", "Canon EOS R5")]
    [InlineData(null, "X100V", "X100V")]
    [InlineData(" FUJIFILM ", null, "FUJIFILM")]
    [InlineData(null, null, null)]
    [InlineData("  ", "", null)]
    public void CameraName_DropsTheMakeWhenTheModelRepeatsIt(string? make, string? model, string? expected) =>
        Assert.Equal(expected, PhotoMetadataService.CameraName(make, model));

    // --- Places ----------------------------------------------------------------------------

    [Theory]
    [InlineData(48.8566, 2.3522, "FR", "France", "Paris")]
    [InlineData(55.7558, 37.6173, "RU", "Russia", "Moscow")]
    [InlineData(55.8920, 37.4400, "RU", "Russia", "Khimki")]       // a town next to a big city keeps its name
    [InlineData(-34.6037, -58.3816, "AR", "Argentina", "Buenos Aires")]
    [InlineData(-18.1416, 178.4419, "FJ", "Fiji", "Suva")]
    [InlineData(43.6880, 7.2600, "FR", "France", "Nice")]           // on the water at the beach
    public void Place_CountryAndNearestCity(double lat, double lon, string code, string country, string city)
    {
        var place = GeoLookup.Find(lat, lon);

        Assert.NotNull(place);
        Assert.Equal(code, place.CountryCode);
        Assert.Equal(country, place.Country);
        Assert.Equal(city, place.City);
    }

    [Fact]
    public void Place_OpenOcean_HasNoCountryOrCity()
    {
        var place = GeoLookup.Find(30, -40);

        Assert.Null(place?.Country);
        Assert.Null(place?.City);
    }

    [Fact]
    public void Place_RussianCountryName()
    {
        Assert.Equal("Франция", GeoLookup.Find(48.8566, 2.3522)!.CountryRu);
    }

    // --- Rule conditions -------------------------------------------------------------------

    [Fact]
    public void Conditions_CameraCountryCityKeywords()
    {
        var file = Photo("a.jpg");

        Assert.True(Matches(RuleField.Camera, RuleOperator.Contains, "eos", file));
        Assert.True(Matches(RuleField.Country, RuleOperator.Is, "France", file));
        Assert.True(Matches(RuleField.Country, RuleOperator.Is, "fr", file));          // ISO code
        Assert.True(Matches(RuleField.Country, RuleOperator.Is, "Франция", file));     // Russian name
        Assert.True(Matches(RuleField.City, RuleOperator.StartsWith, "par", file));
        Assert.True(Matches(RuleField.Keywords, RuleOperator.Is, "family", file));
        Assert.True(Matches(RuleField.Keywords, RuleOperator.Contains, "bea", file));
        Assert.False(Matches(RuleField.Keywords, RuleOperator.Is, "bea", file));
        Assert.False(Matches(RuleField.Country, RuleOperator.Is, "Germany", file));
    }

    [Fact]
    public void Conditions_FilesWithoutTheTag_NeverMatch()
    {
        var bare = Photo("b.jpg", make: null, model: null, lat: null, lon: null, xpKeywords: null);
        var txt = TestData.ItemFromDisk(TestData.WriteFile(Source, "Paris.txt"));

        foreach (var file in new[] { bare, txt })
        {
            Assert.False(Matches(RuleField.Camera, RuleOperator.Contains, "a", file));
            Assert.False(Matches(RuleField.Country, RuleOperator.Contains, "a", file));
            Assert.False(Matches(RuleField.City, RuleOperator.Contains, "Paris", file));
            Assert.False(Matches(RuleField.Keywords, RuleOperator.Contains, "a", file));
        }
    }

    [Fact]
    public void Operators_KeywordsOnlyContainsAndIs_PhotoFieldsAreCheckedLast()
    {
        Assert.Equal([RuleOperator.Contains, RuleOperator.Is], FilterRuleSnapshot.OperatorsFor(RuleField.Keywords));
        Assert.Contains(RuleOperator.EndsWith, FilterRuleSnapshot.OperatorsFor(RuleField.Camera));
        Assert.True(new FilterRuleSnapshot(RuleField.City, RuleOperator.Is, "x").IsExpensive);
        Assert.False(new FilterRuleSnapshot(RuleField.Name, RuleOperator.Is, "x").IsExpensive);
    }

    // --- Template tokens -------------------------------------------------------------------

    [Fact]
    public void FolderTemplate_CountryCityCamera()
    {
        var plan = FileOrganizerService.Plan([Photo("a.jpg")], Request("#country/#city/#camera"));

        Assert.Equal(["France", "Paris", "Canon EOS R5"], plan.Single().DisplaySegments);
    }

    [Fact]
    public void FolderTemplate_MissingTags_GetReadableFolders()
    {
        var bare = Photo("b.jpg", make: null, model: null, lat: null, lon: null, xpKeywords: null);
        var ocean = Photo("c.jpg", lat: 30, lon: -40);

        var plan = FileOrganizerService.Plan([bare, ocean], Request("#country/#city/#camera"));

        var segments = plan.Select(g => string.Join('/', g.DisplaySegments)).Order().ToList();
        Assert.Equal(["No location/No location/Unknown camera", "Unknown country/Unknown city/Canon EOS R5"], segments);
    }

    [Fact]
    public void FolderTemplate_CameraWithSlash_StaysOneFolder()
    {
        var plan = FileOrganizerService.Plan([Photo("a.jpg", make: "Acme", model: "A/B 1")], Request("#camera"));

        Assert.Equal(["Acme A_B 1"], plan.Single().DisplaySegments);
    }

    [Fact]
    public void FileNameTemplate_CityAndCounter()
    {
        var file = Photo("a.jpg");
        var rule = new RoutingRuleSnapshot([new FilterRuleSnapshot(RuleField.Extension, RuleOperator.Is, "jpg")],
            true, "Photos", "#city_#camera_#n");

        var plan = FileOrganizerService.Plan([file], Request(null, rule));

        Assert.Equal("Paris_Canon EOS R5_001.jpg", plan.Single().TargetName(file));
    }

    [Fact]
    public void RouteByCountry_ThenTemplateByCity()
    {
        var paris = Photo("a.jpg");
        var moscow = Photo("b.jpg", lat: 55.7558, lon: 37.6173);
        var rule = new RoutingRuleSnapshot([new FilterRuleSnapshot(RuleField.Country, RuleOperator.Is, "France")],
            true, "France");

        var plan = FileOrganizerService.Plan([paris, moscow], Request("#country/#city", rule));

        var byFile = plan.SelectMany(g => g.Files.Select(f => (f, string.Join('/', g.DisplaySegments))))
            .ToDictionary(x => x.f.FileName, x => x.Item2);
        Assert.Equal("France", byFile["a.jpg"]);
        Assert.Equal("Russia/Moscow", byFile["b.jpg"]);
    }
}
