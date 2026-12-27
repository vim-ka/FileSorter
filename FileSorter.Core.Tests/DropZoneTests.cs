using FileSorter.Models;
using FileSorter.Services;
using FileSorter.ViewModels;

namespace FileSorter.Core.Tests;

/// <summary>Drop zone: files dropped from anywhere organized with a folder's profile; command line; settings.</summary>
public sealed class DropZoneTests : TempDataDirTest
{
    private readonly VmHost _host = new();

    protected override void BeforeDispose() => _host.Dispose();

    private string NewFolder(string name)
    {
        var dir = Path.Combine(TempDir, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string Elsewhere => NewFolder("elsewhere");

    private static FolderProfile Profile(string dir, Action<FolderProfile>? edit = null)
    {
        var p = FolderProfile.CreateDefault(dir);
        p.Method = OrganizeMethod.ByExtension;
        edit?.Invoke(p);
        return p;
    }

    private static void Seed(params FolderProfile[] profiles) =>
        SettingsService.Save(new AppSettings { Folders = [.. profiles] });

    // --- Command line ----------------------------------------------------------------------

    [Fact]
    public void CommandLine_Drop_UsesTheDropFolder()
    {
        var cmd = DropCommand.TryParse(["--drop", @"C:\a.txt", @"D:\b"]);

        Assert.NotNull(cmd);
        Assert.Null(cmd.ProfilePath);
        Assert.Equal([@"C:\a.txt", @"D:\b"], cmd.Paths);
    }

    [Fact]
    public void CommandLine_DropTo_NamesTheFolder()
    {
        var cmd = DropCommand.TryParse(["--DROP-TO", @"D:\Inbox", @"C:\a.txt"]);

        Assert.Equal(@"D:\Inbox", cmd!.ProfilePath);
        Assert.Equal([@"C:\a.txt"], cmd.Paths);
    }

    [Theory]
    [InlineData]
    [InlineData("--tray")]
    [InlineData("--drop-to")]
    [InlineData(@"C:\a.txt")]
    public void CommandLine_NotADrop(params string[] args) => Assert.Null(DropCommand.TryParse(args));

    [Fact]
    public void CommandLine_DropWithoutFiles_IsAnEmptyDrop() =>
        Assert.Empty(DropCommand.TryParse(["--drop"])!.Paths);

    // --- Organizing dropped files ----------------------------------------------------------

    [Fact]
    public async Task Drop_FilesFromElsewhere_GoToTheDestination_AsAnUndoableDropRun()
    {
        var inbox = NewFolder("Inbox");
        var dest = NewFolder("Sorted");
        var src = Elsewhere;
        var a = TestData.WriteFile(src, "a.txt");
        var b = TestData.WriteFile(src, "b.jpg");
        Seed(Profile(inbox, p => p.DestinationFolder = dest));

        await _host.Run(async () =>
        {
            var vm = _host.NewVm();
            var op = await vm.DropAsync([a, b]);

            Assert.True(File.Exists(Path.Combine(dest, "TXT", "a.txt")));
            Assert.True(File.Exists(Path.Combine(dest, "JPG", "b.jpg")));
            Assert.False(File.Exists(a));
            Assert.NotNull(op);
            Assert.True(op.IsDrop);
            Assert.False(op.IsAuto);
            Assert.StartsWith("Drop · Inbox:", op.Description);
            await Wait.UntilAsync(() => vm.HistoryItems.Count == 1);
            var shown = Assert.Single(_host.Notifications.Shown);
            Assert.Equal("Inbox: 2 files organized", shown.Message);
        });
    }

    [Fact]
    public async Task Drop_NoDestination_GoesIntoTheFolderItself()
    {
        var inbox = NewFolder("Inbox");
        var a = TestData.WriteFile(Elsewhere, "a.txt");
        Seed(Profile(inbox));

        await _host.Run(async () =>
        {
            await _host.NewVm().DropAsync([a]);
            Assert.True(File.Exists(Path.Combine(inbox, "TXT", "a.txt")));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Drop_AFolder_TakesItsFiles_SubfoldersOnlyIfTheProfileDoes(bool includeSubfolders)
    {
        var inbox = NewFolder("Inbox");
        var dropped = NewFolder("dropped");
        TestData.WriteFile(dropped, "a.txt");
        var nested = Directory.CreateDirectory(Path.Combine(dropped, "sub")).FullName;
        var deep = TestData.WriteFile(nested, "b.txt");
        Seed(Profile(inbox, p => p.IncludeSubfolders = includeSubfolders));

        await _host.Run(async () =>
        {
            await _host.NewVm().DropAsync([dropped]);

            Assert.True(File.Exists(Path.Combine(inbox, "TXT", "a.txt")));
            Assert.Equal(includeSubfolders, File.Exists(Path.Combine(inbox, "TXT", "b.txt")));
            Assert.Equal(!includeSubfolders, File.Exists(deep));
        });
    }

    [Fact]
    public async Task Drop_RulesApply_AndLeaveInPlaceKeepsUnmatchedFilesWhereTheyAre()
    {
        var inbox = NewFolder("Inbox");
        var src = Elsewhere;
        var txt = TestData.WriteFile(src, "a.txt");
        var pdf = TestData.WriteFile(src, "r.pdf");
        Seed(Profile(inbox, p =>
        {
            p.Unmatched = UnmatchedFilesMode.LeaveInPlace;
            p.Rules.Add(new RoutingRule
            {
                Conditions = [new FilterRule { Field = RuleField.Extension, Operator = RuleOperator.Is, Value = "pdf" }],
                Destination = "Docs"
            });
        }));

        await _host.Run(async () =>
        {
            await _host.NewVm().DropAsync([txt, pdf]);

            Assert.True(File.Exists(Path.Combine(inbox, "Docs", "r.pdf")));
            Assert.True(File.Exists(txt));
        });
    }

    [Fact]
    public async Task Drop_CopyMode_KeepsTheOriginals()
    {
        var inbox = NewFolder("Inbox");
        var a = TestData.WriteFile(Elsewhere, "a.txt");
        Seed(Profile(inbox, p => p.CopyMode = true));

        await _host.Run(async () =>
        {
            await _host.NewVm().DropAsync([a]);

            Assert.True(File.Exists(a));
            Assert.True(File.Exists(Path.Combine(inbox, "TXT", "a.txt")));
        });
    }

    [Fact]
    public async Task Drop_MissingPaths_AreIgnored_NothingLeft_SaysSo()
    {
        var inbox = NewFolder("Inbox");
        Seed(Profile(inbox));

        await _host.Run(async () =>
        {
            var op = await _host.NewVm().DropAsync([Path.Combine(TempDir, "gone.txt")]);

            Assert.Null(op);
            Assert.Equal("Inbox: nothing to organize", Assert.Single(_host.Notifications.Info).Message);
        });
    }

    [Fact]
    public async Task Drop_WithoutAnyFolder_AsksToAddOne()
    {
        var a = TestData.WriteFile(Elsewhere, "a.txt");

        await _host.Run(async () =>
        {
            var op = await _host.NewVm().DropAsync([a]);

            Assert.Null(op);
            Assert.True(File.Exists(a));
            Assert.Contains("Add a folder", Assert.Single(_host.Notifications.Info).Message);
        });
    }

    [Fact]
    public async Task DropTo_AnyFolder_UsesTheSharedOptions_InsideThatFolder()
    {
        var inbox = NewFolder("Inbox");
        var photos = NewFolder("Photos");
        var other = NewFolder("Other");
        var src = Elsewhere;
        var a = TestData.WriteFile(src, "a.txt");
        var b = TestData.WriteFile(src, "b.txt");
        Seed(Profile(inbox), Profile(photos, p => p.Method = OrganizeMethod.ByAlphabet));

        await _host.Run(async () =>
        {
            var vm = _host.NewVm();
            vm.SelectedMethod = OrganizeMethod.ByAlphabet; // the main screen's options, not the folder's own
            await vm.DropAsync([a], inbox);
            await vm.DropAsync([b], other); // not in the list

            Assert.True(File.Exists(Path.Combine(inbox, "A", "a.txt")));
            Assert.True(File.Exists(Path.Combine(other, "B", "b.txt")));
        });
    }

    [Fact]
    public async Task Drop_WaitsWhileTheFolderIsBusy()
    {
        var inbox = NewFolder("Inbox");
        var a = TestData.WriteFile(Elsewhere, "a.txt");
        Seed(Profile(inbox));

        await _host.Run(async () =>
        {
            var vm = _host.NewVm();
            Assert.True(vm.Gate.TryEnter(inbox));
            var drop = vm.DropAsync([a]);
            await Task.Delay(400);
            Assert.False(drop.IsCompleted);
            Assert.True(vm.IsDropRunning);
            Assert.True(File.Exists(a));

            vm.Gate.Exit(inbox);
            await drop;
            Assert.True(File.Exists(Path.Combine(inbox, "TXT", "a.txt")));
            Assert.False(vm.IsDropRunning);
        });
    }

    [Fact]
    public async Task UndoOfADrop_PutsFilesBack_WithoutPausingTheFoldersAuto()
    {
        var inbox = NewFolder("Inbox");
        var a = TestData.WriteFile(Elsewhere, "a.txt");
        Seed(Profile(inbox, p => p.Auto.Enabled = true));

        await _host.Run(async () =>
        {
            var vm = _host.NewVm();
            await vm.DropAsync([a]);
            await Wait.UntilAsync(() => vm.HistoryItems.Count == 1 && vm.UndoOperationCommand.CanExecute(vm.HistoryItems[0]));

            vm.UndoOperationCommand.Execute(vm.HistoryItems[0]);

            await Wait.UntilAsync(() => File.Exists(a));
            Assert.False(vm.Folders.Single().Profile.Auto.IsPaused);
        });
    }

    // --- Settings --------------------------------------------------------------------------

    [Fact]
    public async Task DropFolder_DefaultsToTheFirst_ChoicePersists_RemovedFallsBack()
    {
        var inbox = NewFolder("Inbox");
        var photos = NewFolder("Photos");
        Seed(Profile(inbox), Profile(photos));

        await _host.Run(() =>
        {
            var vm = _host.NewVm();
            Assert.Equal(inbox, vm.DropFolder!.FullPath);

            vm.SelectDropFolderCommand.Execute(vm.Folders[1]);
            Assert.Equal(photos, vm.DropFolder!.FullPath);
            Assert.True(vm.Folders[1].IsDropFolder);
            Assert.False(vm.Folders[0].IsDropFolder);
            vm.SaveSettings();

            var again = _host.NewVm();
            Assert.Equal(photos, again.DropFolder!.FullPath);

            again.RemoveFolderCommand.Execute(again.Folders[1]);
            Assert.Equal(inbox, again.DropFolder!.FullPath);
        });
    }

    [Fact]
    public async Task DropZone_OnOff_PositionAndLock_Persist_AndKeepTheAppInTheTray()
    {
        Seed(Profile(NewFolder("Inbox")));

        await _host.Run(() =>
        {
            var vm = _host.NewVm();
            Assert.False(vm.KeepRunningInBackground);

            vm.DropZoneEnabled = true;
            vm.DropZoneLocked = true;
            vm.SaveDropZonePosition(100.5, 200);

            Assert.True(vm.KeepRunningInBackground);
            Assert.Equal([true], _host.SendTo.Calls);
            vm.SaveSettings();

            var again = _host.NewVm();
            Assert.True(again.DropZoneEnabled);
            Assert.True(again.DropZoneLocked);
            Assert.Equal((100.5, 200.0), (again.DropZoneLeft, again.DropZoneTop));

            again.DropZoneEnabled = false;
            Assert.Equal([true, false], _host.SendTo.Calls);
        });
    }

    [Fact]
    public async Task DropZoneOn_MissingSendToEntry_IsRecreatedAtStartup()
    {
        SettingsService.Save(new AppSettings { DropZone = new DropZoneSettings { Enabled = true } });

        await _host.Run(() =>
        {
            _host.NewVm();
            Assert.Equal([true], _host.SendTo.Calls);
            _host.NewVm(); // the entry exists now
            Assert.Equal([true], _host.SendTo.Calls);
        });
    }

    [Fact]
    public async Task Folders_GetDistinctColorsInListOrder()
    {
        Seed(Profile(NewFolder("A")), Profile(NewFolder("B")), Profile(NewFolder("C")));

        await _host.Run(() =>
        {
            var vm = _host.NewVm();
            Assert.Equal(3, vm.Folders.Select(f => f.Color).Distinct().Count());
            Assert.Equal(FolderColors.For(0), vm.Folders[0].Color);

            _host.Dialogs.Folders.Enqueue(NewFolder("D"));
            vm.AddFolderCommand.Execute(null);
            Assert.Equal(FolderColors.For(0), vm.Folders[0].Color); // the new one is first now
            Assert.Equal(FolderColors.For(1), vm.Folders[1].Color);
        });
    }
}
