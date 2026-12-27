using FileSorter.Models;
using FileSorter.Services;
using FileSorter.ViewModels;

namespace FileSorter.Core.Tests;

/// <summary>The auto-organize screen edits the selected folder's own profile, never the main screen's options.</summary>
public sealed class AutoScreenTests : TempDataDirTest
{
    private readonly VmHost _host = new();

    protected override void BeforeDispose() => _host.Dispose();

    private string NewFolder(string name)
    {
        var dir = Path.Combine(TempDir, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public Task SelectingAFolder_ShowsItsOwnProfile() => _host.Run(() =>
    {
        var dir = NewFolder("Dl");
        var profile = FolderProfile.CreateDefault(dir);
        profile.Method = OrganizeMethod.ByDate;
        profile.Template = "#year";
        profile.DestinationFolder = @"D:\Sorted";
        profile.CopyMode = true;
        profile.Rules.Add(PlannerTests.Rule("Pics", RuleField.Extension, RuleOperator.Is, "jpg"));
        SettingsService.Save(new AppSettings { Manual = FolderProfile.CreateDefault(""), Folders = [profile] });
        var vm = _host.NewVm();

        vm.SelectedFolder = vm.Folders.Single();

        Assert.Equal("Dl", vm.AutoFolderName);
        Assert.Equal(OrganizeMethod.ByDate, vm.AutoMethod);
        Assert.Equal("#year", vm.AutoTemplate);
        Assert.Equal(@"D:\Sorted", vm.AutoDestinationFolder);
        Assert.Equal("Sorted", vm.AutoDestinationDisplay);
        Assert.True(vm.AutoCopyMode);
        Assert.Equal("Pics", Assert.Single(vm.AutoRules).Destination);
        Assert.Empty(vm.Rules); // the main screen has its own rules

        vm.SelectedFolder = null;
        Assert.Empty(vm.AutoRules);
        Assert.Empty(vm.AutoCategories);
    });

    [Fact]
    public Task Edits_GoIntoTheFolderProfile_AndArePersisted() => _host.Run(async () =>
    {
        var dir = NewFolder("Dl");
        var vm = _host.NewVm();
        var folder = _host.AddFolder(vm, dir);

        vm.AutoMethod = OrganizeMethod.ByExtension;
        vm.AutoTemplate = "#ext";
        vm.AutoCopyMode = true;
        vm.AutoUnmatched = UnmatchedFilesMode.LeaveInPlace;

        Assert.Equal(OrganizeMethod.ByExtension, folder.Profile.Method);
        Assert.Equal("#ext", folder.Profile.Template);
        Assert.True(folder.Profile.CopyMode);
        Assert.Equal(UnmatchedFilesMode.LeaveInPlace, folder.Profile.Unmatched);
        // The main screen's options are untouched
        Assert.Equal(OrganizeMethod.ByType, vm.SelectedMethod);
        Assert.False(vm.CopyMode);

        await Wait.UntilAsync(() => SettingsService.Load().Folders.SingleOrDefault()?.Template == "#ext");
    });

    [Fact]
    public Task AutoRules_AddMoveRemove_InTheFolderProfile() => _host.Run(() =>
    {
        var vm = _host.NewVm();
        var folder = _host.AddFolder(vm, NewFolder("Dl"));

        vm.AddAutoRuleCommand.Execute(null);
        vm.AddAutoRuleCommand.Execute(null);
        vm.AutoRules[0].Destination = "A";
        vm.AutoRules[1].Destination = "B";
        Assert.Equal(["A", "B"], folder.Profile.Rules.Select(r => r.Destination));
        Assert.Empty(vm.SharedProfile.Rules);

        // The rule commands serve both lists
        Assert.False(vm.MoveRuleUpCommand.CanExecute(vm.AutoRules[0]));
        Assert.True(vm.MoveRuleUpCommand.CanExecute(vm.AutoRules[1]));
        vm.MoveRuleUpCommand.Execute(vm.AutoRules[1]);
        Assert.Equal(["B", "A"], folder.Profile.Rules.Select(r => r.Destination));

        vm.RemoveRuleCommand.Execute(vm.AutoRules[0]);
        Assert.Equal(["A"], folder.Profile.Rules.Select(r => r.Destination));
        Assert.Equal(["A"], vm.AutoRules.Select(r => r.Destination));
    });

    [Fact]
    public Task AutoRuleEdit_DefersTheFoldersRuns() => _host.Run(() =>
    {
        var dir = NewFolder("Dl");
        var vm = _host.NewVm();
        _host.AddFolder(vm, dir);
        vm.AutoEnabled = true;
        vm.AddAutoRuleCommand.Execute(null);

        Assert.True(vm.Engine.IsDeferred(dir));
    });

    [Fact]
    public Task FileTypes_UntickingOne_TurnsFiltersOnAndKeepsTheOthers() => _host.Run(() =>
    {
        var vm = _host.NewVm();
        var folder = _host.AddFolder(vm, NewFolder("Dl"));
        folder.Profile.ApplyFilters = false;
        folder.Profile.DisabledCategories.Add("Music"); // ignored while filters are off
        vm.SelectedFolder = null;
        vm.SelectedFolder = folder;
        Assert.All(vm.AutoCategories, c => Assert.True(c.IsSelected));

        vm.AutoCategories.Single(c => c.Key == "Images").IsSelected = false;

        Assert.True(folder.Profile.ApplyFilters);
        Assert.Equal(["Images"], folder.Profile.DisabledCategories);
    });

    [Fact]
    public Task AddAutoFolder_AddsItUnchecked_AndSelectsIt() => _host.Run(() =>
    {
        var dir = NewFolder("Dl");
        var vm = _host.NewVm();
        _host.Dialogs.Folders.Enqueue(dir);

        vm.AddAutoFolderCommand.Execute(null);

        var folder = Assert.Single(vm.Folders);
        Assert.False(folder.IsChecked); // not organized from the main screen
        Assert.Same(folder, vm.SelectedFolder);
    });

    [Fact]
    public Task OpenAutoScreen_SelectsTheGivenFolder_OrTheFirstWithAutoOn() => _host.Run(() =>
    {
        var vm = _host.NewVm();
        var a = _host.AddFolder(vm, NewFolder("A"));
        var b = _host.AddFolder(vm, NewFolder("B"));
        b.Profile.Auto.Enabled = true;
        vm.SelectedFolder = null;
        var requests = 0;
        vm.AutoScreenRequested += () => requests++;

        vm.OpenAutoScreenCommand.Execute(null);
        Assert.Same(b, vm.SelectedFolder);

        vm.OpenAutoScreenCommand.Execute(a);
        Assert.Same(a, vm.SelectedFolder);
        Assert.Equal(2, requests);
    });

    [Fact]
    public Task WhileOrganizing_AnotherFolderCanBeSelected_AndItsProfileIsShown() => _host.Run(() =>
    {
        var vm = _host.NewVm();
        var a = _host.AddFolder(vm, NewFolder("A"));
        var b = _host.AddFolder(vm, NewFolder("B"));
        b.Profile.Template = "#ext";
        vm.SelectedFolder = a;
        vm.IsOrganizing = true;

        vm.SelectedFolder = b;

        Assert.Same(b, vm.SelectedFolder);
        Assert.Equal("#ext", vm.AutoTemplate);
        vm.AutoCopyMode = true;
        Assert.True(b.Profile.CopyMode);
        Assert.False(a.Profile.CopyMode);
    });

    [Fact]
    public Task DateAndBatchOptions_ShowForTheirMethod_AndAreStored() => _host.Run(() =>
    {
        var vm = _host.NewVm();
        var folder = _host.AddFolder(vm, NewFolder("Dl"));

        vm.AutoMethod = OrganizeMethod.ByDate;
        Assert.True(vm.AutoShowDatePanel);
        Assert.False(vm.AutoShowBatchPanel);
        vm.AutoDateGranularity = DateGranularity.Year;
        Assert.Equal(DateGranularity.Year, folder.Profile.DateGranularity);

        vm.AutoMethod = OrganizeMethod.Batch;
        Assert.True(vm.AutoShowBatchPanel);
        vm.AutoBatchSize = 1000;
        vm.AutoBatchSize = 7; // not an offered size
        Assert.Equal(1000, folder.Profile.BatchSize);
    });

    [Fact]
    public Task PickingAMethod_WhileATemplateDecides_AsksToClearIt() => _host.Run(() =>
    {
        var vm = _host.NewVm();
        var folder = _host.AddFolder(vm, NewFolder("Dl"));
        vm.AutoTemplate = "#year/#type";
        Assert.True(vm.AutoUsesTemplate);
        Assert.False(vm.AutoShowDatePanel);

        _host.Dialogs.Answers.Enqueue(false);
        vm.AutoMethod = OrganizeMethod.ByExtension;
        Assert.Equal("#year/#type", folder.Profile.Template);
        Assert.Equal(OrganizeMethod.ByType, folder.Profile.Method);

        _host.Dialogs.Answers.Enqueue(true);
        vm.AutoMethod = OrganizeMethod.ByExtension;
        Assert.Equal("", folder.Profile.Template);
        Assert.Equal(OrganizeMethod.ByExtension, folder.Profile.Method);
        Assert.False(vm.AutoUsesTemplate);
    });

    [Fact]
    public Task TurningAutoOn_FirstRunWaitsForTheSettingsToBeQuiet() => _host.Run(async () =>
    {
        var dir = NewFolder("Dl");
        var file = Path.Combine(dir, "a.txt");
        File.WriteAllText(file, "x");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
        _host.AutoOptions = AutoOrganizeOptions.Default with { Debounce = TimeSpan.FromMilliseconds(600) };
        var vm = _host.NewVm();
        _host.AddFolder(vm, dir);

        vm.AutoEnabled = true;
        await Task.Delay(300);
        vm.AutoDestinationFolder = Path.Combine(TempDir, "Sorted"); // set up right after turning it on
        await Task.Delay(400);
        Assert.True(File.Exists(file)); // nothing moved while the settings were being edited

        await Wait.UntilAsync(() => File.Exists(Path.Combine(TempDir, "Sorted", "Documents", "a.txt")));
        Assert.False(File.Exists(file));
    });

    [Fact]
    public Task DecliningToClearTheTemplate_TellsTheComboBoxAfterItsUpdate() => _host.Run(async () =>
    {
        var vm = _host.NewVm();
        _host.AddFolder(vm, NewFolder("Dl"));
        vm.AutoTemplate = "#ext";
        var raised = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.AutoMethod)) raised++; };

        vm.AutoMethod = OrganizeMethod.ByDate; // declined: no answer queued
        Assert.Equal(0, raised); // not during the setter: WPF would ignore it

        await Wait.UntilAsync(() => raised == 1);
        Assert.Equal(OrganizeMethod.ByType, vm.AutoMethod);
    });
}
