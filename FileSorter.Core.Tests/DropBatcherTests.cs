using FileSorter.Services;

namespace FileSorter.Core.Tests;

/// <summary>
/// Explorer's context menu starts the program once per selected item: drops that arrive close
/// together are merged into one drop per target folder.
/// </summary>
public sealed class DropBatcherTests
{
    /// <summary>Delays the test completes by hand, in order.</summary>
    private sealed class ManualDelays
    {
        private readonly List<TaskCompletionSource> _pending = [];

        public Task Delay(TimeSpan _)
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_pending) _pending.Add(tcs);
            return tcs.Task;
        }

        public int Count
        {
            get { lock (_pending) return _pending.Count; }
        }

        /// <summary>Lets every delay started so far elapse and waits for the flushes they cause.</summary>
        public async Task ElapseAllAsync()
        {
            List<TaskCompletionSource> all;
            lock (_pending)
            {
                all = [.. _pending];
                _pending.Clear();
            }
            foreach (var tcs in all) tcs.SetResult();
            await Task.Delay(50);
        }
    }

    private readonly ManualDelays _delays = new();
    private readonly List<DropCommand> _flushed = [];

    private DropBatcher NewBatcher() => new(TimeSpan.FromMilliseconds(500), drop =>
    {
        lock (_flushed) _flushed.Add(drop);
        return Task.CompletedTask;
    }, _delays.Delay);

    [Fact]
    public async Task OneDrop_IsFlushedAfterTheQuietTime()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(null, [@"C:\a.txt"]));

        Assert.Empty(_flushed);
        await _delays.ElapseAllAsync();

        var drop = Assert.Single(_flushed);
        Assert.Null(drop.ProfilePath);
        Assert.Equal([@"C:\a.txt"], drop.Paths);
    }

    [Fact]
    public async Task DropsArrivingTogether_AreMergedIntoOne()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(null, [@"C:\a.txt"]));
        batcher.Add(new DropCommand(null, [@"C:\b.txt"]));
        batcher.Add(new DropCommand(null, [@"C:\c.txt", @"C:\d"]));
        await _delays.ElapseAllAsync();

        var drop = Assert.Single(_flushed);
        Assert.Equal([@"C:\a.txt", @"C:\b.txt", @"C:\c.txt", @"C:\d"], drop.Paths);
    }

    [Fact]
    public async Task SamePathTwice_IsKeptOnce()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(null, [@"C:\a.txt"]));
        batcher.Add(new DropCommand(null, [@"c:\A.TXT", @"C:\b.txt"]));
        await _delays.ElapseAllAsync();

        Assert.Equal([@"C:\a.txt", @"C:\b.txt"], Assert.Single(_flushed).Paths);
    }

    [Fact]
    public async Task DifferentTargetFolders_StaySeparate_InArrivalOrder()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(@"D:\Photos", [@"C:\a.jpg"]));
        batcher.Add(new DropCommand(null, [@"C:\b.txt"]));
        batcher.Add(new DropCommand(@"d:\photos\", [@"C:\c.jpg"]));
        await _delays.ElapseAllAsync();

        Assert.Equal(2, _flushed.Count);
        Assert.Equal(@"D:\Photos", _flushed[0].ProfilePath);
        Assert.Equal([@"C:\a.jpg", @"C:\c.jpg"], _flushed[0].Paths);
        Assert.Null(_flushed[1].ProfilePath);
        Assert.Equal([@"C:\b.txt"], _flushed[1].Paths);
    }

    [Fact]
    public async Task OnlyTheLastQuietTimeFlushes()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(null, [@"C:\a.txt"]));
        batcher.Add(new DropCommand(null, [@"C:\b.txt"]));
        Assert.Equal(2, _delays.Count);

        await _delays.ElapseAllAsync();

        // The first delay was superseded by the second drop: one flush, not two
        Assert.Single(_flushed);
    }

    [Fact]
    public async Task ADropAfterAFlush_StartsANewBatch()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(null, [@"C:\a.txt"]));
        await _delays.ElapseAllAsync();
        batcher.Add(new DropCommand(null, [@"C:\b.txt"]));
        await _delays.ElapseAllAsync();

        Assert.Equal(2, _flushed.Count);
        Assert.Equal([@"C:\b.txt"], _flushed[1].Paths);
    }

    [Fact]
    public async Task ADropWithoutPaths_IsIgnored()
    {
        var batcher = NewBatcher();
        batcher.Add(new DropCommand(null, []));
        await _delays.ElapseAllAsync();

        Assert.Empty(_flushed);
    }

    [Fact]
    public async Task AFailingFlush_DoesNotStopTheOthers()
    {
        var flushed = new List<string?>();
        var batcher = new DropBatcher(TimeSpan.FromMilliseconds(500), drop =>
        {
            lock (flushed) flushed.Add(drop.ProfilePath);
            return drop.ProfilePath == @"D:\Bad" ? Task.FromException(new IOException()) : Task.CompletedTask;
        }, _delays.Delay);
        batcher.Add(new DropCommand(@"D:\Bad", [@"C:\a.txt"]));
        batcher.Add(new DropCommand(@"D:\Good", [@"C:\b.txt"]));
        await _delays.ElapseAllAsync();

        Assert.Equal([@"D:\Bad", @"D:\Good"], flushed);
    }
}
