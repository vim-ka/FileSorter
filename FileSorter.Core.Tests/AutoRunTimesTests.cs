using FileSorter.Models;
using FileSorter.Services;

namespace FileSorter.Core.Tests;

public class AutoRunTimesTests
{
    private static readonly DateTime Now = new(2026, 11, 3, 12, 0, 0);

    [Theory]
    [InlineData("2026-11-03 14:05", "14:05")]
    [InlineData("2026-11-03 00:00", "00:00")]
    [InlineData("2026-11-02 23:59", "yesterday 23:59")]
    [InlineData("2026-11-04 09:30", "tomorrow 09:30")]
    [InlineData("2026-10-28 08:00", "28 Oct 08:00")]
    [InlineData("2025-12-31 18:00", "31 Dec 2025 18:00")]
    public void FormatWhen_RelativeToToday(string when, string expected)
    {
        Assert.Equal(expected, AutoRunTimes.FormatWhen(DateTime.Parse(when, System.Globalization.CultureInfo.InvariantCulture), Now));
    }

    private static OrganizeOperation Op(string folder, bool auto, int files, int duplicates = 0, DateTime? at = null) => new()
    {
        SourceFolder = folder,
        IsAuto = auto,
        Timestamp = at ?? Now,
        Moves = [.. Enumerable.Range(0, files).Select(_ => new FileMove()),
                 .. Enumerable.Range(0, duplicates).Select(_ => new FileMove { WasDuplicate = true })]
    };

    [Fact]
    public void LastRunText_CountsFilesNotDuplicates()
    {
        Assert.Equal("Not run yet", AutoRunTimes.LastRunText(null, Now));
        Assert.Equal("Last run 11:30 · 3 files", AutoRunTimes.LastRunText(Op("A", true, 3, 2, Now.AddMinutes(-30)), Now));
        Assert.Equal("Last run 12:00 · 1 file", AutoRunTimes.LastRunText(Op("A", true, 1), Now));

        var undone = Op("A", true, 2);
        undone.IsUndone = true;
        Assert.Equal("Last run 12:00 · 2 files (undone)", AutoRunTimes.LastRunText(undone, Now));
    }

    [Fact]
    public void NextRunText_NullWithoutSchedule()
    {
        Assert.Null(AutoRunTimes.NextRunText(null, Now));
        Assert.Equal("Next run tomorrow 12:00", AutoRunTimes.NextRunText(Now.AddDays(1), Now));
    }

    [Fact]
    public void LastAutoRun_LatestAutoOperationOfTheFolder()
    {
        var a1 = Op(@"C:\A", true, 1);
        var manual = Op(@"C:\A", false, 1);
        var b = Op(@"C:\B", true, 1);
        var a2 = Op(@"c:\a\", true, 2);

        Assert.Same(a2, AutoRunTimes.LastAutoRun([a1, a2, manual, b], @"C:\A"));
        Assert.Null(AutoRunTimes.LastAutoRun([manual, b], @"C:\A"));
    }
}
