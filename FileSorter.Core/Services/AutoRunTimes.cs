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
        var days = (when.Date - now.Date).Days;
        return days switch
        {
            0 => time,
            -1 => $"yesterday {time}",
            1 => $"tomorrow {time}",
            _ => when.ToString(when.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture) + " " + time
        };
    }

    /// <summary>"Last run 14:05 · 3 files" (files moved or copied, not duplicates), "Not run yet" without one.</summary>
    public static string LastRunText(OrganizeOperation? lastRun, DateTime now)
    {
        if (lastRun == null) return "Not run yet";
        var count = lastRun.Moves.Count(m => !m.WasDuplicate);
        var text = $"Last run {FormatWhen(lastRun.Timestamp, now)} · {count} {(count == 1 ? "file" : "files")}";
        return lastRun.IsUndone ? text + " (undone)" : text;
    }

    /// <summary>"Next run 16:05", or null when nothing is scheduled.</summary>
    public static string? NextRunText(DateTime? nextRun, DateTime now) =>
        nextRun is { } next ? $"Next run {FormatWhen(next, now)}" : null;

    /// <summary>The folder's latest auto operation in <paramref name="history"/> (oldest first).</summary>
    public static OrganizeOperation? LastAutoRun(IEnumerable<OrganizeOperation> history, string folder) =>
        history.LastOrDefault(op => op.IsAuto && PathKey.Equal(op.SourceFolder, folder));
}
