using System.Text.RegularExpressions;
using FileSorter.Localization;
using FileSorter.Models;
using FileSorter.Services;
using FileSorter.ViewModels;

namespace FileSorter.Core.Tests;

/// <summary>EN/RU texts, plural forms, per-profile folder-name language, switching the UI language.</summary>
public sealed class LocalizationTests : TempDataDirTest
{
    private readonly VmHost _host = new();
    private readonly List<FileCategory> _categories = FileCategoryService.GetDefaultCategories();

    protected override void BeforeDispose()
    {
        _host.Dispose();
        Strings.SetLanguage(Strings.English);
    }

    private static T InRussian<T>(Func<T> body)
    {
        Strings.SetLanguage(Strings.Russian);
        try { return body(); }
        finally { Strings.SetLanguage(Strings.English); }
    }

    private OrganizeRequest Request(OrganizeMethod method, string language, string? template = null) =>
        new(@"C:\x", null, method, template, "yyyy-MM", _categories, null, [], UnmatchedFilesMode.OrganizeNormally,
            false, false, FolderLanguage: language);

    private static string Root(IReadOnlyList<PlannedGroup> plan) => string.Join('/', Assert.Single(plan).DisplaySegments);

    // --- Resources -------------------------------------------------------------------------

    [Fact]
    public void EveryKey_HasBothLanguages_WithTheSamePlaceholders()
    {
        var en = Strings.AllIn(Strings.English);
        var ru = Strings.AllIn(Strings.Russian);

        Assert.True(en.Count > 200, $"only {en.Count} English strings");
        Assert.Empty(en.Keys.Except(ru.Keys));
        Assert.Empty(ru.Keys.Except(en.Keys));
        foreach (var key in en.Keys)
        {
            static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order());
            Assert.True(Holes(en[key]) == Holes(ru[key]), $"{key}: {en[key]} / {ru[key]}");
            Assert.False(string.IsNullOrWhiteSpace(ru[key]), key);
        }
    }

    [Theory]
    [InlineData(1, "1 файл")]
    [InlineData(2, "2 файла")]
    [InlineData(4, "4 файла")]
    [InlineData(5, "5 файлов")]
    [InlineData(11, "11 файлов")]
    [InlineData(12, "12 файлов")]
    [InlineData(21, "21 файл")]
    [InlineData(22, "22 файла")]
    [InlineData(111, "111 файлов")]
    [InlineData(0, "0 файлов")]
    public void RussianPlurals(int n, string expected) => Assert.Equal(expected, InRussian(() => Strings.Count(n, "Files")));

    [Fact]
    public void EnglishPlurals()
    {
        Assert.Equal("1 file", Strings.Count(1, "Files"));
        Assert.Equal("2 files", Strings.Count(2, "Files"));
    }

    [Fact]
    public void Resolve_FollowsTheSetting_ElseWindows()
    {
        Assert.Equal("ru", Strings.Resolve("ru"));
        Assert.Equal("en", Strings.Resolve("en"));
        Assert.Contains(Strings.Resolve(null), Strings.Languages);
        Assert.Contains(Strings.Resolve("de"), Strings.Languages);
    }

    [Fact]
    public void EnumNames_AreTranslated()
    {
        Assert.Equal("last N days", Strings.EnumName(RuleOperator.LastDays));
        Assert.Equal("Ключевые слова", InRussian(() => Strings.EnumName(RuleField.Keywords)));
    }

    // --- Folder names follow the profile, not the UI ---------------------------------------

    [Fact]
    public void FolderNames_InTheProfilesLanguage_WhateverTheUiLanguage()
    {
        var pdf = TestData.Item(@"C:\x\a.pdf");

        Assert.Equal("Документы", Root(FileOrganizerService.Plan([pdf], Request(OrganizeMethod.ByType, "ru"))));
        Assert.Equal("Documents", InRussian(() => Root(FileOrganizerService.Plan([pdf], Request(OrganizeMethod.ByType, "en")))));
    }

    [Fact]
    public void FolderNames_Russian_ForEveryKindOfGeneratedFolder()
    {
        var noExt = TestData.Item(@"C:\x\README", size: 10);
        var big = TestData.Item(@"C:\x\movie.mkv", size: 2L * 1024 * 1024 * 1024);

        Assert.Equal("Без расширения", Root(FileOrganizerService.Plan([noExt], Request(OrganizeMethod.ByExtension, "ru"))));
        Assert.Equal("Огромные (больше 1 ГБ)", Root(FileOrganizerService.Plan([big], Request(OrganizeMethod.BySize, "ru"))));
        Assert.Equal("Без даты", Root(FileOrganizerService.Plan([TestData.Item(@"C:\x\p.png")], Request(OrganizeMethod.ByDateTaken, "ru"))));
        Assert.Equal("Видео/Огромные/Без места/Неизвестная камера",
            Root(FileOrganizerService.Plan([big], Request(OrganizeMethod.ByType, "ru", "#type/#size/#country/#camera"))));
    }

    [Fact]
    public void FolderNames_CountryInRussian_FromGps()
    {
        var dir = TestData.NewTempDir("loc");
        var photo = TestData.ItemFromDisk(ExifJpeg.Write(Path.Combine(dir, "a.jpg"), lat: 48.8566, lon: 2.3522));

        Assert.Equal("Франция/Paris", Root(FileOrganizerService.Plan([photo], Request(OrganizeMethod.ByType, "ru", "#country/#city"))));
    }

    [Fact]
    public void RenameTemplate_TypeToken_InTheFolderLanguage()
    {
        var file = TestData.Item(@"C:\x\a.pdf");
        var rule = new RoutingRuleSnapshot([new FilterRuleSnapshot(RuleField.Extension, RuleOperator.Is, "pdf")], true, "", "#type");

        var plan = FileOrganizerService.Plan([file], Request(OrganizeMethod.ByType, "ru") with { Rules = [rule] });

        Assert.Equal("Документы.pdf", plan.Single().TargetName(file));
    }

    [Fact]
    public void NewProfile_TakesTheUiLanguage_OldProfilesAreEnglish()
    {
        Assert.Equal("ru", InRussian(() => FolderProfile.CreateDefault(@"C:\x").FolderLanguage));
        Assert.Equal("en", FolderProfile.CreateDefault(@"C:\x").FolderLanguage);

        // settings.json from before localization: no FolderLanguage
        File.WriteAllText(Path.Combine(TempDir, "settings.json"),
            """{ "Version": 2, "Folders": [ { "FullPath": "C:\\x", "Name": "x", "Method": "ByType" } ] }""");
        var legacy = InRussian(() => SettingsService.Load()).Folders.Single();
        Assert.Equal("en", OrganizeRequest.FromProfile(legacy, _categories).FolderLanguage);
    }

    // --- UI texts --------------------------------------------------------------------------

    [Fact]
    public void AutoStatusLine_InRussian()
    {
        var now = new DateTime(2026, 11, 3, 15, 0, 0);
        var op = new OrganizeOperation { Timestamp = now.AddDays(-1).Date.AddHours(14).AddMinutes(5), IsAuto = true,
            Moves = [new FileMove(), new FileMove(), new FileMove()] };

        Assert.Equal("Последний запуск вчера 14:05 · 3 файла", InRussian(() => AutoRunTimes.LastRunText(op, now)));
        Assert.Equal("Следующий запуск 5 нояб. 08:00", InRussian(() => AutoRunTimes.NextRunText(new DateTime(2026, 11, 5, 8, 0, 0), now)));
    }

    [Fact]
    public async Task SwitchingLanguage_PersistsRaisesAndTranslatesTexts()
    {
        var dir = Path.Combine(TempDir, "Inbox");
        Directory.CreateDirectory(dir);
        SettingsService.Save(new AppSettings { Folders = [FolderProfile.CreateDefault(dir)] });

        await _host.Run(() =>
        {
            var vm = _host.NewVm();
            var raised = 0;
            vm.LanguageChanged += () => raised++;
            Assert.Equal("ORGANIZE", vm.OrganizeButtonText);

            vm.LanguageSetting = Strings.Russian;

            Assert.Equal("ru", vm.Language);
            Assert.Equal("ru", vm.LanguageSetting);
            Assert.Equal(1, raised);
            Assert.Equal("РАЗЛОЖИТЬ", vm.OrganizeButtonText);
            Assert.Equal("Отметьте папку, чтобы разложить её", vm.StatusText);
            Assert.Equal("Inbox: разложено — 3 файла",
                MainViewModel.AutoNotificationMessage("Inbox", [new OrganizeOperation { Moves = [new(), new(), new()] }]));
            vm.SaveSettings();
            Assert.Equal("ru", SettingsService.Load().Language);

            vm.LanguageSetting = Strings.English;
            Assert.Equal("en", vm.Language);
            Assert.Equal("ORGANIZE", vm.OrganizeButtonText);
        });
    }

    [Fact]
    public async Task LanguageSetting_LikeWindows_IsStoredAsNull()
    {
        SettingsService.Save(new AppSettings { Language = Strings.Russian });
        Strings.SetLanguage(Strings.Russian);
        try
        {
            await _host.Run(() =>
            {
                var vm = _host.NewVm();
                Assert.Equal("ru", vm.LanguageSetting);

                vm.LanguageSetting = MainViewModel.SystemLanguage;

                Assert.Equal(MainViewModel.SystemLanguage, vm.LanguageSetting);
                Assert.Equal(Strings.Resolve(null), vm.Language);
                vm.SaveSettings();
                Assert.Null(SettingsService.Load().Language);
            });
        }
        finally
        {
            Strings.SetLanguage(Strings.English);
        }
    }

    [Fact]
    public async Task FolderLanguage_OfTheSelectedFolder_IsEditable_AndChangesThePreview()
    {
        var dir = Path.Combine(TempDir, "Inbox");
        Directory.CreateDirectory(dir);
        TestData.WriteFile(dir, "a.pdf");
        SettingsService.Save(new AppSettings { Folders = [FolderProfile.CreateDefault(dir)] });

        await _host.Run(async () =>
        {
            var vm = _host.NewVm();
            var folder = vm.Folders.Single();
            vm.SelectedFolder = folder;
            folder.IsChecked = true;
            await Wait.UntilAsync(() => vm.CategoryStatsItems.Any(s => s.Name == "Documents"));
            Assert.Equal("Documents", vm.CategoryStatsItems.Single(s => s.Name == "Documents").CategoryKey);

            vm.FolderLanguage = "ru";

            Assert.Equal("ru", folder.Profile.FolderLanguage);
            await Wait.UntilAsync(() => vm.CategoryStatsItems.Any(s => s.Name == "Документы"));
            Assert.Equal("Documents", vm.CategoryStatsItems.Single(s => s.Name == "Документы").CategoryKey);
        });
    }
}
