using FileSorter.Localization;
using System.Globalization;
using FileSorter.Models;

namespace FileSorter.Services;

/// <summary>Texts of the auto-organize status line: the folder's last auto run and its next scheduled run.</summary>
public static class AutoRunTimes
{
    /// <summary>"14:05" today, "yesterday 14:05", "tomorrow 14:05", otherwise "3 Nov 14:05" (local times).</summary>
    public static string FormatWhen(DateTime when, DateTime now)
    {
        var time = when.ToString("HH:mm", CultureInfo.InvariantCulture);
        var culture = Strings.Culture;
        var days = (when.Date - now.Date).Days;
        return days switch
        {
            0 => time,
            -1 => Strings.Format("When.Yesterday", time),
            1 => Strings.Format("When.Tomorrow", time),
            _ => when.ToString(when.Year == now.Year ? "d MMM" : "d MMM yyyy", culture) + " " + time
        };
    }

    /// <summary>"Last run 14:05 · 3 files" (files moved or copied, not duplicates), "Not run yet" without one.</summary>
    public static string LastRunText(OrganizeOperation? lastRun, DateTime now)
    {
        if (lastRun == null) return Strings.Get("Auto.NotRunYet");
        var count = lastRun.Moves.Count(m => !m.WasDuplicate);
        var text = Strings.Format("Auto.LastRun", FormatWhen(lastRun.Timestamp, now), Strings.Count(count, "Files"));
        return lastRun.IsUndone ? text + Strings.Get("Auto.Undone") : text;
    }

    /// <summary>"Next run 16:05", or null when nothing is scheduled.</summary>
    public static string? NextRunText(DateTime? nextRun, DateTime now) =>
        nextRun is { } next ? Strings.Format("Auto.NextRun", FormatWhen(next, now)) : null;

    /// <summary>The folder's latest auto operation in <paramref name="history"/> (oldest first).</summary>
    public static OrganizeOperation? LastAutoRun(IEnumerable<OrganizeOperation> history, string folder) =>
        history.LastOrDefault(op => op.IsAuto && PathKey.Equal(op.SourceFolder, folder));
}
