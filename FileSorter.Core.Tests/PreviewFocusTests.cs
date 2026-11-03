using FileSorter.Models;
using FileSorter.Services;
using FileSorter.ViewModels;

namespace FileSorter.Core.Tests;

public class PreviewFocusTests : TempDataDirTest
{
    private readonly VmHost _host = new();
    private readonly List<FileCategory> _categories = FileCategoryService.GetDefaultCategories();
    private static readonly RgbColor[] Colors = [new(1, 1, 1), new(2, 2, 2), new(3, 3, 3)];

    protected override void BeforeDispose() => _host.Dispose();

    private OrganizeRequest Request(string source, OrganizeMethod method) =>
        new(source, null, method, null, "yyyy-MM", _categories, null, [],
            UnmatchedFilesMode.OrganizeNormally, false, false);

    private static List<FileItem> Items(string dir, params string[] names) =>
        names.Select(n => TestData.Item(Path.Combine(dir, n))).ToList();

    private PreviewResult Build(params PreviewSource[] sources) =>
        PreviewBuilder.Build(sources, Colors, _ => null);

    [Fact]
    public void Stats_ListTheGroupsTheyCover_RestEntryCoversTheSmallGroups()
    {
        var names = Enumerable.Range(0, PreviewBuilder.MaxStatsGroups + 2).Select(i => $"f.e{i}").ToList();
        names.Add("g.e0"); // e0 is the biggest group, so it is shown
        var result = Build(new PreviewSource("A", Request(@"C:\a", OrganizeMethod.ByExtension), Items(@"C:\a", [.. names])));

        var e0 = result.Stats.Single(s => s.Name == "E0");
        Assert.Equal(["E0"], e0.GroupNames);
        var rest = Assert.Single(result.Stats, s => s.IsRest);
        Assert.Equal(3, rest.GroupNames.Count);
        Assert.Equal(rest.Count, rest.GroupNames.Count);
        var all = result.Stats.SelectMany(s => s.GroupNames).ToList();
        Assert.Equal(result.GroupCount, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Apply_KeepsOnlyFocusedGroups_InTreeAndList_AcrossFolders()
    {
        var result = Build(
            new PreviewSource("A", Request(@"C:\a", OrganizeMethod.ByExtension), Items(@"C:\a", "1.txt", "2.jpg", "3.jpg")),
            new PreviewSource("B", Request(@"C:\b", OrganizeMethod.ByExtension), Items(@"C:\b", "4.jpg", "5.pdf")));

        var focused = PreviewFocus.Apply(result, new HashSet<string>(["jpg"], StringComparer.OrdinalIgnoreCase));

        Assert.Equal(2, focused.Roots.Count);
        Assert.All(focused.Roots, r => Assert.Equal("JPG", Assert.Single(r.Children).Name));
        Assert.Equal(["A/JPG", "B/JPG"], focused.ViewGroups.Select(g => g.Key));
        Assert.Equal(3, focused.FileCount);
        // the full result is left alone
        Assert.Equal(2, result.Roots[0].Children.Count);
    }

    [Fact]
    public void Apply_WithoutFocus_ReturnsEverything()
    {
        var result = Build(new PreviewSource("A", Request(@"C:\a", OrganizeMethod.ByExtension), Items(@"C:\a", "1.txt", "2.jpg")));

        var all = PreviewFocus.Apply(result, null);

        Assert.Same(result.Roots, all.Roots);
        Assert.Same(result.ViewGroups, all.ViewGroups);
        Assert.Equal(2, all.FileCount);
    }

    private async Task<MainViewModel> VmWithFilesAsync()
    {
        var dir = TestData.NewTempDir("focus");
        TestData.WriteFile(dir, "a.txt");
        TestData.WriteFile(dir, "b.jpg");
        TestData.WriteFile(dir, "c.jpg");
        var vm = _host.NewVm();
        _host.Dialogs.Folders.Enqueue(dir);
        vm.AddFolderCommand.Execute(null);
        vm.SelectedMethod = OrganizeMethod.ByExtension;
        await Wait.UntilAsync(() => !vm.IsScanning && vm.CategoryStatsItems.Count == 2
                                    && vm.StatusText.Contains("3 of 3 files will be organized"));
        return vm;
    }

    private static List<string> TreeGroups(MainViewModel vm) =>
        vm.PreviewItems.SelectMany(r => r.Children).Select(c => c.Name).ToList();

    [Fact]
    public Task FocusGroup_ShowsOnlyThatGroup_ClickAgainShowsAll() => _host.Run(async () =>
    {
        var vm = await VmWithFilesAsync();

        vm.FocusGroupCommand.Execute("JPG");

        Assert.Equal("JPG", vm.FocusedGroup);
        Assert.Equal(["JPG"], TreeGroups(vm));
        Assert.Single(vm.ViewFileGroups);
        Assert.Equal("2", vm.ChartTotalText);
        Assert.Equal("JPG", vm.ChartSubText);
        Assert.Contains("ORGANIZE still applies to all 3 files", vm.StatusText);
        Assert.Equal(3, vm.TotalFiles); // organize still covers every file

        vm.FocusGroupCommand.Execute("JPG");

        Assert.Null(vm.FocusedGroup);
        Assert.Equal(["JPG", "TXT"], TreeGroups(vm));
        Assert.Equal("3", vm.ChartTotalText);
        Assert.Equal("TOTAL ITEMS", vm.ChartSubText);
        Assert.Contains("3 of 3 files will be organized", vm.StatusText);
    });

    [Fact]
    public Task FocusGroup_NullOrCenterClick_ClearsFocus_OtherSegmentSwitches() => _host.Run(async () =>
    {
        var vm = await VmWithFilesAsync();
        vm.FocusGroupCommand.Execute("JPG");

        vm.FocusGroupCommand.Execute("TXT");
        Assert.Equal(["TXT"], TreeGroups(vm));

        vm.FocusGroupCommand.Execute(null);
        Assert.Null(vm.FocusedGroup);
        Assert.Equal(2, TreeGroups(vm).Count);

        vm.FocusGroupCommand.Execute("NOPE"); // not on the chart — ignored
        Assert.Null(vm.FocusedGroup);
    });

    [Fact]
    public Task Focus_ClearsWhenTheGroupDisappears() => _host.Run(async () =>
    {
        var vm = await VmWithFilesAsync();
        vm.FocusGroupCommand.Execute("JPG");

        vm.SelectedMethod = OrganizeMethod.ByType;
        await Wait.UntilAsync(() => vm.FocusedGroup == null);

        Assert.Equal(["Documents", "Images"], TreeGroups(vm).Order());
    });

    [Fact]
    public Task Focus_SurvivesARefresh_WhenTheGroupStillExists() => _host.Run(async () =>
    {
        var vm = await VmWithFilesAsync();
        vm.FocusGroupCommand.Execute("JPG");

        var before = vm.CategoryStatsItems[0];
        vm.DestinationSubfolderPattern = "#ext"; // same groups, new preview
        await Wait.UntilAsync(() => vm.CategoryStatsItems.Count == 2 && !ReferenceEquals(vm.CategoryStatsItems[0], before));

        Assert.Equal("JPG", vm.FocusedGroup);
        Assert.Equal(["JPG"], TreeGroups(vm));
    });

    [Fact]
    public Task ClearFocusCommand_ShowsAll() => _host.Run(async () =>
    {
        var vm = await VmWithFilesAsync();
        vm.FocusGroupCommand.Execute("TXT");
        Assert.True(vm.HasFocus);

        vm.ClearFocusCommand.Execute(null);

        Assert.False(vm.HasFocus);
        Assert.Equal(2, TreeGroups(vm).Count);
    });
}
