namespace FileSorter.Services;

/// <summary>
/// Merges drops that arrive close together into one drop per target folder. A file manager's
/// context menu starts the program once per selected item; without this every file would be its
/// own run (and its own history entry and notification). A batch is handed on after
/// <c>quiet</c> passes without a new drop; batches keep their order of arrival, paths their order
/// within a batch, each path once. Call <see cref="Add"/> on one thread (the UI thread).
/// </summary>
public sealed class DropBatcher
{
    private readonly TimeSpan _quiet;
    private readonly Func<DropCommand, Task> _flush;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly object _lock = new();
    private readonly List<Batch> _pending = [];
    private int _generation;

    private sealed class Batch(string? profilePath)
    {
        public string? ProfilePath { get; } = profilePath;
        public List<string> Paths { get; } = [];
        public HashSet<string> Seen { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <param name="flush">Organizes one merged drop; its failures are swallowed.</param>
    /// <param name="delay">Waits the quiet time (tests replace it).</param>
    public DropBatcher(TimeSpan quiet, Func<DropCommand, Task> flush, Func<TimeSpan, Task>? delay = null)
    {
        _quiet = quiet;
        _flush = flush;
        _delay = delay ?? (t => Task.Delay(t));
    }

    public void Add(DropCommand drop)
    {
        if (drop.Paths.Count == 0) return;
        int generation;
        lock (_lock)
        {
            var batch = _pending.FirstOrDefault(b => SameTarget(b.ProfilePath, drop.ProfilePath));
            if (batch == null)
            {
                batch = new Batch(drop.ProfilePath);
                _pending.Add(batch);
            }
            foreach (var path in drop.Paths)
            {
                if (batch.Seen.Add(Key(path)))
                    batch.Paths.Add(path);
            }
            generation = ++_generation;
        }
        _ = FlushWhenQuietAsync(generation);
    }

    private async Task FlushWhenQuietAsync(int generation)
    {
        await _delay(_quiet);
        List<Batch> batches;
        lock (_lock)
        {
            // A later drop restarted the wait
            if (generation != _generation) return;
            batches = [.. _pending];
            _pending.Clear();
        }
        foreach (var batch in batches)
        {
            try
            {
                await _flush(new DropCommand(batch.ProfilePath, batch.Paths));
            }
            catch (Exception)
            {
                // The flush reports its own failures; the next batches still run
            }
        }
    }

    private static bool SameTarget(string? a, string? b) =>
        a == null || b == null ? a == b : PathKey.Equal(a, b);

    private static string Key(string path)
    {
        try
        {
            return PathKey.Normalize(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
