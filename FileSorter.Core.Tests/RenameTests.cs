using FileSorter.Models;
using FileSorter.Services;

namespace FileSorter.Core.Tests;

/// <summary>Rename while organizing: file-name templates of routing rules.</summary>
public sealed class RenameTests : TempDataDirTest
{
    private readonly List<FileCategory> _categories = FileCategoryService.GetDefaultCategories();
    private static readonly DateTime Oct15 = new(2026, 10, 15, 9, 30, 0);

    private string Source => Path.Combine(TempDir, "src");
    private string Target => Path.Combine(TempDir, "out");

    public RenameTests()
    {
        Directory.CreateDirectory(Source);
    }

    private static FilterRuleSnapshot Ext(string ext) => new(RuleField.Extension, RuleOperator.Is, ext);

    private static RoutingRuleSnapshot Rule(string ext, string destination, string? nameTemplate) =>
        new([Ext(ext)], true, destination, nameTemplate);

    private OrganizeRequest Request(params RoutingRuleSnapshot[] rules) => new(Source, Target, OrganizeMethod.ByExtension, null,
        "yyyy-MM", _categories, null, rules, UnmatchedFilesMode.OrganizeNormally, false, false);

    private FileItem Write(string name, DateTime? modified = null, string? dir = null)
    {
        var path = TestData.WriteFile(dir ?? Source, name);
        File.SetLastWriteTime(path, modified ?? Oct15);
        return TestData.ItemFromDisk(path);
    }

    /// <summary>Planned names by folder (relative to the target), sorted.</summary>
    private static Dictionary<string, List<string>> Names(IReadOnlyList<PlannedGroup> plan) =>
        plan.ToDictionary(g => string.Join('/', g.DisplaySegments),
            g => g.Files.Select(g.TargetName).Order(StringComparer.OrdinalIgnoreCase).ToList());

    [Fact]
    public void DateTakenAndCounter_FallBackToModifiedDate_KeepExtension()
    {
        var files = new[] { Write("b.txt"), Write("a.txt"), Write("c.TXT", Oct15.AddDays(1)) };

        var plan = FileOrganizerService.Plan(files, Request(Rule("txt", "Notes", "#datetaken_#n")));

        Assert.Equal(["2026-10-15_001.txt", "2026-10-15_002.txt", "2026-10-16_001.TXT"], Names(plan)["Notes"]);
        // Natural order of the original names decides the numbers
        var group = plan.Single();
        Assert.Equal("2026-10-15_001.txt", group.TargetName(files[1]));
    }

    [Fact]
    public void Counter_SkipsNumbersTakenInTheTargetFolder()
    {
        var notes = Path.Combine(Target, "Notes");
        Directory.CreateDirectory(notes);
        TestData.WriteFile(notes, "2026-10-15_001.txt");
        TestData.WriteFile(notes, "2026-10-15_003.txt");
        var files = new[] { Write("a.txt"), Write("b.txt") };

        var plan = FileOrganizerService.Plan(files, Request(Rule("txt", "Notes", "#date_#n")));

        Assert.Equal(["2026-10-15_002.txt", "2026-10-15_004.txt"], Names(plan)["Notes"]);
    }

    [Fact]
    public void NameClash_WithoutCounter_AppendsAnIndex()
    {
        var notes = Path.Combine(Target, "Notes");
        Directory.CreateDirectory(notes);
        TestData.WriteFile(notes, "2026-10-15.txt");
        var files = new[] { Write("a.txt"), Write("b.txt") };

        var plan = FileOrganizerService.Plan(files, Request(Rule("txt", "Notes", "#date")));

        Assert.Equal(["2026-10-15 (2).txt", "2026-10-15 (3).txt"], Names(plan)["Notes"]);
    }

    [Fact]
    public void Tokens_NameFolderTypeExtYearMonth_AndInvalidCharactersReplaced()
    {
        var file = Write("Report.pdf");

        var plan = FileOrganizerService.Plan([file],
            Request(Rule("pdf", "", "#folder-#type-#ext-#year-#month-#name?:x")));

        Assert.Equal("src-Documents-pdf-2026-10-Report__x.pdf", plan.Single().TargetName(file));
    }

    [Fact]
    public void FilesOfRulesWithoutTemplate_AndUnmatchedFiles_KeepTheirNames()
    {
        var txt = Write("a.txt");
        var jpg = Write("photo.jpg");
        var doc = Write("x.docx");

        var plan = FileOrganizerService.Plan([txt, jpg, doc],
            Request(Rule("txt", "Notes", null), Rule("jpg", "", "#date")));

        var names = Names(plan);
        Assert.Equal(["a.txt"], names["Notes"]);
        Assert.Equal(["2026-10-15.jpg"], names["JPG"]); // a rule without folder: organized by the method, still renamed
        Assert.Equal(["x.docx"], names["DOCX"]);
    }

    [Fact]
    public void FileAlreadyInItsFolder_IsNotRenamedAgain()
    {
        var notes = Path.Combine(Target, "Notes");
        var placed = Write("2026-10-15_001.txt", dir: Directory.CreateDirectory(notes).FullName);
        var fresh = Write("a.txt");
        var request = Request(Rule("txt", "Notes", "#date_#n")) with { SourceFolder = TempDir };

        var plan = FileOrganizerService.Plan([placed, fresh], request);

        var group = plan.Single();
        Assert.Equal("2026-10-15_001.txt", group.TargetName(placed));
        Assert.Equal("2026-10-15_002.txt", group.TargetName(fresh));
    }

    [Fact]
    public void TemplateWithNothingUsable_KeepsTheName()
    {
        var file = Write("a.txt");

        var plan = FileOrganizerService.Plan([file], Request(Rule("txt", "Notes", " .. ")));

        Assert.Equal("a.txt", plan.Single().TargetName(file));
    }

    [Fact]
    public void Snapshot_BlankTemplate_IsNull()
    {
        var rule = new RoutingRule { Conditions = [new FilterRule { Field = RuleField.Extension, Value = "txt" }], FileNameTemplate = "  " };
        Assert.Null(rule.Snapshot()!.FileNameTemplate);

        rule.FileNameTemplate = " #date ";
        Assert.Equal("#date", rule.Snapshot()!.FileNameTemplate);
    }

    [Fact]
    public void Preview_ShowsTheNewNames()
    {
        var file = Write("a.txt");

        var preview = FileOrganizerService.GeneratePreview([file], Request(Rule("txt", "Notes", "#date")));

        Assert.Equal("2026-10-15.txt", preview.Single().Children.Single().Name);
    }

    [Fact]
    public async Task Organize_RenamesAndMoves_UndoRestoresNameAndPlace()
    {
        var file = Write("a.txt");
        var organizer = new FileOrganizerService(new CopyJournal());

        var op = await organizer.OrganizeAsync([file], Request(Rule("txt", "Notes", "#date_#n")), RunContext.NewManual());

        var renamed = Path.Combine(Target, "Notes", "2026-10-15_001.txt");
        Assert.True(File.Exists(renamed));
        Assert.False(File.Exists(file.FullPath));
        Assert.Equal(renamed, op.Moves.Single().DestinationPath);

        var undo = await organizer.UndoOperationAsync(op);

        Assert.Equal(1, undo.Restored);
        Assert.True(File.Exists(file.FullPath));
        Assert.False(File.Exists(renamed));
    }

    [Fact]
    public async Task NameTakenInTheTarget_WithoutRename_GetsTwoThenThree_LikeRenamedFiles()
    {
        var notes = Path.Combine(Target, "Notes");
        Directory.CreateDirectory(notes);
        TestData.WriteFile(notes, "a.txt");
        TestData.WriteFile(notes, "a (2).txt");
        var file = Write("a.txt");
        var organizer = new FileOrganizerService(new CopyJournal());

        var op = await organizer.OrganizeAsync([file], Request(Rule("txt", "Notes", null)), RunContext.NewManual());

        Assert.Equal(Path.Combine(notes, "a (3).txt"), op.Moves.Single().DestinationPath);
        Assert.False(File.Exists(Path.Combine(notes, "a (1).txt")));
    }

    [Fact]
    public async Task CopyMode_TheCopyGetsTheNewName_OriginalUntouched()
    {
        var file = Write("a.txt");
        var organizer = new FileOrganizerService(new CopyJournal());

        await organizer.OrganizeAsync([file], Request(Rule("txt", "Notes", "#date")) with { CopyMode = true },
            RunContext.NewManual());

        Assert.True(File.Exists(file.FullPath));
        Assert.True(File.Exists(Path.Combine(Target, "Notes", "2026-10-15.txt")));
    }

    [Fact]
    public void Settings_KeepTheTemplate()
    {
        var profile = FolderProfile.CreateDefault(Source);
        profile.Rules.Add(new RoutingRule { FileNameTemplate = "#datetaken_#n" });
        SettingsService.Save(new AppSettings { Folders = [profile] });

        Assert.Equal("#datetaken_#n", SettingsService.Load().Folders.Single().Rules.Single().FileNameTemplate);
    }
}
