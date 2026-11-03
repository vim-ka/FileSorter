using FileSorter.Models;
using FileSorter.Services;

namespace FileSorter.Core.Tests;

public class BatchTests : IDisposable
{
    private readonly string _root = TestData.NewTempDir("batch");
    private readonly List<FileCategory> _categories = FileCategoryService.GetDefaultCategories();

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private OrganizeRequest Request(int batchSize) => new(_root, null, OrganizeMethod.Batch, null, "yyyy-MM",
        _categories, null, [], UnmatchedFilesMode.OrganizeNormally, false, false, batchSize);

    private List<FileItem> Items(params string[] names) =>
        names.Select(n => TestData.Item(Path.Combine(_root, n))).ToList();

    private static Dictionary<string, List<string>> Folders(IReadOnlyList<PlannedGroup> plan) =>
        plan.ToDictionary(g => string.Join('/', g.DisplaySegments), g => g.Files.Select(f => f.FileName).ToList());

    [Fact]
    public void SplitsIntoFullRangeFolders_InNaturalNameOrder()
    {
        var files = Items("img10.jpg", "IMG2.jpg", "img1.jpg", "b.txt", "a.txt");

        var plan = FileOrganizerService.Plan(files, Request(10) with { BatchSize = 2 });

        var folders = Folders(plan);
        Assert.Equal(["a.txt", "b.txt"], folders["1-2"]);
        Assert.Equal(["img1.jpg", "IMG2.jpg"], folders["3-4"]);
        Assert.Equal(["img10.jpg"], folders["5-6"]);
    }

    [Fact]
    public void LastBatch_IsNamedByItsFullRange()
    {
        var plan = FileOrganizerService.Plan(Items("a.txt", "b.txt", "c.txt"), Request(10));

        Assert.Equal("1-10", Assert.Single(plan).DisplaySegments.Single());
    }

    [Fact]
    public void FillsFreeSlotsOfExistingBatchFolders_First()
    {
        var first = Directory.CreateDirectory(Path.Combine(_root, "1-10")).FullName;
        for (int i = 0; i < 8; i++)
            TestData.WriteFile(first, $"old{i}.txt");
        var files = Items("a.txt", "b.txt", "c.txt", "d.txt");

        var folders = Folders(FileOrganizerService.Plan(files, Request(10)));

        Assert.Equal(["a.txt", "b.txt"], folders["1-10"]);
        Assert.Equal(["c.txt", "d.txt"], folders["11-20"]);
    }

    [Fact]
    public void FillsHolesLeftInEarlierBatches()
    {
        Directory.CreateDirectory(Path.Combine(_root, "1-10")); // emptied by the user
        var second = Directory.CreateDirectory(Path.Combine(_root, "11-20")).FullName;
        for (int i = 0; i < 10; i++)
            TestData.WriteFile(second, $"old{i}.txt");

        var folders = Folders(FileOrganizerService.Plan(Items("a.txt"), Request(10)));

        Assert.Equal(["a.txt"], folders["1-10"]);
    }

    [Fact]
    public void IgnoresFoldersOfAnotherBatchSizeOrName()
    {
        var other = Directory.CreateDirectory(Path.Combine(_root, "1-100")).FullName;
        TestData.WriteFile(other, "old.txt");
        var odd = Directory.CreateDirectory(Path.Combine(_root, "2-11")).FullName;
        TestData.WriteFile(odd, "old.txt");

        var folders = Folders(FileOrganizerService.Plan(Items("a.txt"), Request(10)));

        Assert.Equal(["a.txt"], folders["1-10"]);
    }

    [Fact]
    public void FilesAlreadyInABatchFolder_StayThere()
    {
        var first = Directory.CreateDirectory(Path.Combine(_root, "1-2")).FullName;
        var inside = TestData.WriteFile(first, "z.txt");
        var files = Items("a.txt", "b.txt");
        files.Add(TestData.ItemFromDisk(inside)); // scanned with "include subfolders"

        var folders = Folders(FileOrganizerService.Plan(files, Request(10) with { BatchSize = 2 }));

        Assert.Equal(["z.txt", "a.txt"], folders["1-2"]);
        Assert.Equal(["b.txt"], folders["3-4"]);
    }

    [Fact]
    public void UsesDestinationFolder_WhenSet()
    {
        var dest = TestData.NewTempDir("batchdest");
        try
        {
            var full = Directory.CreateDirectory(Path.Combine(dest, "1-1")).FullName;
            TestData.WriteFile(full, "old.txt");

            var plan = FileOrganizerService.Plan(Items("a.txt"), Request(1) with { DestinationFolder = dest });

            var group = Assert.Single(plan);
            Assert.Equal(Path.Combine(dest, "2-2"), group.FolderPath);
        }
        finally
        {
            Directory.Delete(dest, true);
        }
    }

    [Fact]
    public async Task Organize_MovesFilesIntoBatches_AndUndoRestoresThem()
    {
        TestData.RedirectAppData();
        var files = new[] { "a.txt", "b.txt", "c.txt" }
            .Select(n => TestData.ItemFromDisk(TestData.WriteFile(_root, n))).ToList();
        var service = new FileOrganizerService();

        var operation = await service.OrganizeAsync(files, Request(10) with { BatchSize = 2 }, RunContext.NewManual());

        Assert.True(File.Exists(Path.Combine(_root, "1-2", "a.txt")));
        Assert.True(File.Exists(Path.Combine(_root, "1-2", "b.txt")));
        Assert.True(File.Exists(Path.Combine(_root, "3-4", "c.txt")));

        await service.UndoOperationAsync(operation);

        Assert.True(File.Exists(Path.Combine(_root, "c.txt")));
    }

    [Fact]
    public void Preview_OrdersBatchFoldersNumerically()
    {
        var files = Enumerable.Range(1, 12).Select(i => $"f{i}.txt").ToArray();

        var preview = FileOrganizerService.GeneratePreview(Items(files), Request(1));

        Assert.Equal(Enumerable.Range(1, 12).Select(i => $"{i}-{i}"), preview.Select(p => p.Name));
    }

    [Theory]
    [InlineData("a2", "a10", -1)]
    [InlineData("A1", "a1", 0)]
    [InlineData("a", "b", -1)]
    [InlineData("x010", "x9", 1)]
    [InlineData("1-100", "101-200", -1)]
    public void NaturalComparer_ComparesDigitRunsAsNumbers(string a, string b, int sign)
    {
        Assert.Equal(sign, Math.Sign(NaturalComparer.Instance.Compare(a, b)));
    }
}
