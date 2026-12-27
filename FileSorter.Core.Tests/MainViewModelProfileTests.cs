using FileSorter.Models;
using FileSorter.ViewModels;

namespace FileSorter.Core.Tests;

public class MainViewModelProfileTests : TempDataDirTest
{
    private readonly VmHost _host = new();

    protected override void BeforeDispose() => _host.Dispose();

    private FakeDialogs _dialogs => _host.Dialogs;

    private MainViewModel NewVm() =>
        _host.NewVm();

    private FolderViewModel AddFolder(MainViewModel vm, string path)
    {
        _dialogs.Folders.Enqueue(path);
        vm.AddFolderCommand.Execute(null);
        // Adding checks the folder; selecting it lets the Auto* properties edit its auto settings
        var folder = vm.Folders.First(f => FileSorter.Services.PathKey.Equal(f.FullPath, path));
        vm.SelectedFolder = folder;
        return folder;
    }

        [Fact]
    public Task AddFolder_ManyFolders_NoneEvicted() => _host.Run(() =>
    {
        var vm = NewVm();
        for (int i = 0; i < 15; i++)
            AddFolder(vm, TestData.NewTempDir($"F{i}"));

        Assert.Equal(15, vm.Folders.Count);
    });

    [Fact]
    public Task AddFolder_NewFolderGoesToTop() => _host.Run(() =>
    {
        var vm = NewVm();
        AddFolder(vm, TestData.NewTempDir("A"));
        var b = AddFolder(vm, TestData.NewTempDir("B"));

        Assert.Same(b, vm.Folders[0]);
    });

    [Fact]
    public Task AddFolder_ExistingPathDifferentCase_SelectsExisting() => _host.Run(() =>
    {
        var path = TestData.NewTempDir("Case");
        var vm = NewVm();
        var a = AddFolder(vm, path);
        AddFolder(vm, TestData.NewTempDir("Other"));

        var again = AddFolder(vm, path.ToUpperInvariant() + Path.DirectorySeparatorChar);

        Assert.Same(a, again);
        Assert.Equal(2, vm.Folders.Count);
    });

    [Fact]
    public Task TemplateWithTokens_OverridesTheMethod_AndAMethodButtonAsksToClearIt() => _host.Run(() =>
    {
        var vm = NewVm();
        AddFolder(vm, TestData.NewTempDir("A"));
        vm.SelectedMethod = OrganizeMethod.ByAlphabet;
        Assert.Equal(OrganizeMethod.ByAlphabet, vm.ActiveMethod);

        vm.DestinationSubfolderPattern = "#ext";

        Assert.True(vm.UsesTemplate);
        Assert.Null(vm.ActiveMethod);          // no method button is lit while the template decides
        Assert.False(vm.ShowCountBadge);

        // "No": the template stays and still decides
        vm.SetMethodCommand.Execute(OrganizeMethod.ByType);
        Assert.Single(_dialogs.Questions);
        Assert.Contains("#ext", _dialogs.Questions[0]);
        Assert.Equal("#ext", vm.DestinationSubfolderPattern);
        Assert.Equal(OrganizeMethod.ByAlphabet, vm.SelectedMethod);
        Assert.Null(vm.ActiveMethod);

        // "Yes": the template is cleared and the method applies
        _dialogs.Answers.Enqueue(true);
        vm.SetMethodCommand.Execute(OrganizeMethod.ByType);

        Assert.Equal("", vm.DestinationSubfolderPattern);
        Assert.False(vm.UsesTemplate);
        Assert.Equal(OrganizeMethod.ByType, vm.ActiveMethod);

        vm.DestinationSubfolderPattern = "Sorted";   // plain text, no tokens: the method still applies
        Assert.False(vm.UsesTemplate);
        vm.SetMethodCommand.Execute(OrganizeMethod.ByDate);
        Assert.Equal(OrganizeMethod.ByDate, vm.ActiveMethod);
        Assert.Equal(2, _dialogs.Questions.Count);  // no question without a template
    });

    // ---- One set of options for every checked folder (the main screen) ----

    [Fact]
    public Task Options_AreShared_NotPerFolder() => _host.Run(() =>
    {
        var vm = NewVm();
        var a = AddFolder(vm, TestData.NewTempDir("A"));
        vm.CopyMode = true;
        vm.SelectedMethod = OrganizeMethod.ByDate;
        var b = AddFolder(vm, TestData.NewTempDir("B"));

        // Adding (or selecting) another folder doesn't switch the options
        Assert.True(vm.CopyMode);
        Assert.Equal(OrganizeMethod.ByDate, vm.SelectedMethod);
        vm.SelectedFolder = a;
        Assert.True(vm.CopyMode);

        // The folders' own profiles (auto-organize) are not touched by the main screen
        Assert.False(a.Profile.CopyMode);
        Assert.False(b.Profile.CopyMode);
        Assert.Equal(OrganizeMethod.ByType, a.Profile.Method);
    });

    [Fact]
    public Task ClickOnAFolderRow_ChecksAndUnchecksIt() => _host.Run(() =>
    {
        var vm = NewVm();
        var a = AddFolder(vm, TestData.NewTempDir("A"));
        Assert.True(a.IsChecked); // added folders are checked

        vm.SelectFolderCommand.Execute(a);
        Assert.False(a.IsChecked);
        Assert.DoesNotContain(a, vm.OrganizeTargets);

        vm.SelectFolderCommand.Execute(a);
        Assert.True(a.IsChecked);
    });

    [Fact]
    public Task CategoryToggle_IsSharedAndPersisted() => _host.Run(() =>
    {
        var vm = NewVm();
        AddFolder(vm, TestData.NewTempDir("A"));
        AddFolder(vm, TestData.NewTempDir("B"));

        vm.ToggleCategoryCommand.Execute("Images");
        vm.SaveSettings();
        var vm2 = NewVm();

        Assert.False(vm2.Categories.Single(c => c.Name == "Images").IsSelected);
        Assert.All(vm2.Categories.Where(c => c.Name != "Images"), c => Assert.True(c.IsSelected));
    });

    [Fact]
    public Task SaveAndReload_RestoresTheFoldersAndTheSharedOptions() => _host.Run(() =>
    {
        var pathA = TestData.NewTempDir("A");
        var pathB = TestData.NewTempDir("B");
        var dest = TestData.NewTempDir("Dest");
        var vm = NewVm();
        AddFolder(vm, pathA);
        AddFolder(vm, pathB);
        vm.CopyMode = true;
        vm.SelectedMethod = OrganizeMethod.ByDate;
        vm.SelectedDateGranularity = DateGranularity.Day;
        vm.DestinationSubfolderPattern = "#year/#ext";
        vm.DestinationFolder = dest;
        vm.IncludeSubfolders = false;
        vm.SkipDuplicates = true;
        vm.ApplyFilters = false;

        vm.SaveSettings();
        var vm2 = NewVm();

        Assert.Equal([pathB, pathA], vm2.Folders.Select(f => f.FullPath));
        Assert.True(vm2.CopyMode);
        Assert.Equal(OrganizeMethod.ByDate, vm2.SelectedMethod);
        Assert.Equal(DateGranularity.Day, vm2.SelectedDateGranularity);
        Assert.Equal("#year/#ext", vm2.DestinationSubfolderPattern);
        Assert.Equal(dest, vm2.DestinationFolder);
        Assert.False(vm2.IncludeSubfolders);
        Assert.True(vm2.SkipDuplicates);
        Assert.False(vm2.ApplyFilters);
    });

    [Fact]
    public Task Options_AreSaved_EvenWithoutFolders() => _host.Run(() =>
    {
        var vm = NewVm();
        vm.CopyMode = true;
        vm.SaveSettings();

        Assert.True(NewVm().CopyMode);
    });

    [Fact]
    public Task BatchSize_IsPersisted() => _host.Run(() =>
    {
        var vm = NewVm();
        AddFolder(vm, TestData.NewTempDir("A"));
        vm.SetMethodCommand.Execute(OrganizeMethod.Batch);
        Assert.True(vm.ShowBatchPanel);
        Assert.False(vm.ShowDatePanel);
        Assert.False(vm.ShowCountBadge);
        Assert.Equal(100, vm.SelectedBatchSize);

        vm.SetBatchSizeCommand.Execute(1000);
        vm.SetBatchSizeCommand.Execute(7); // not one of the choices — ignored
        Assert.Equal(1000, vm.SelectedBatchSize);

        vm.SaveSettings();
        var vm2 = NewVm();
        Assert.Equal(OrganizeMethod.Batch, vm2.SelectedMethod);
        Assert.Equal(1000, vm2.SelectedBatchSize);
    });

    [Fact]
    public Task RemoveFolder_RemovesIt_TheOptionsStay() => _host.Run(() =>
    {
        var vm = NewVm();
        var a = AddFolder(vm, TestData.NewTempDir("A"));
        var b = AddFolder(vm, TestData.NewTempDir("B"));
        vm.CopyMode = true;

        vm.RemoveFolderCommand.Execute(a);
        Assert.Equal([b], vm.Folders);
        vm.RemoveFolderCommand.Execute(b);
        Assert.Empty(vm.Folders);
        Assert.Null(vm.SelectedFolder);
        Assert.True(vm.CopyMode);

        vm.SaveSettings();
        Assert.Empty(NewVm().Folders);
    });

    [Theory]
    [InlineData(false, false, AutoStatus.Off)]
    [InlineData(true, false, AutoStatus.On)]
    [InlineData(true, true, AutoStatus.Paused)]
    public void FolderViewModel_RefreshStatus(bool enabled, bool paused, AutoStatus expected)
    {
        var profile = FolderProfile.CreateDefault(TestData.NewTempDir("S"));
        profile.Auto.Enabled = enabled;
        profile.Auto.IsPaused = paused;
        var f = new FolderViewModel(profile);

        f.RefreshStatus(pauseAll: false);
        Assert.Equal(expected, f.AutoStatus);

        f.RefreshStatus(pauseAll: true);
        Assert.Equal(enabled ? AutoStatus.Paused : AutoStatus.Off, f.AutoStatus);
    }
}
