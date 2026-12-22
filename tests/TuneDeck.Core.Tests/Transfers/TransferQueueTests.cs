using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.Core.Tests.Transfers;

/// <summary>The queue end to end over a real <see cref="PlayerConnection"/> and the fake player (ADR 0004).</summary>
public sealed class TransferQueueTests : IDisposable
{
    private readonly Bench _bench = new();
    private readonly FakeDiscovery _discovery = new();
    private readonly PlayerConnection _connection;
    private readonly TransferQueue _queue;
    private readonly DeviceSnapshot _player;

    public TransferQueueTests()
    {
        _discovery.Plugged.Add(() => _bench.Player);
        _connection = new PlayerConnection(_discovery, _bench.Log);
        _player = _connection.Refresh().Snapshot!;
        _queue = new TransferQueue(
            _connection,
            (storage, capability) => new PlayerOperations(storage, capability, _bench.Trash, _bench.Staging, _bench.Tags, _bench.Log),
            _bench.Log);
    }

    public void Dispose()
    {
        _queue.Dispose();
        _connection.Dispose();
        _bench.Dispose();
    }

    private FakeStorage Player => _bench.Player;

    private async Task<QueueSummary> Run(IEnumerable<TransferItem> items)
    {
        QueueSummary? summary = null;
        _queue.Finished += (_, e) => summary = e.Summary;
        _queue.Enqueue(items);
        await _queue.Completion;
        return summary!;
    }

    private IReadOnlyList<TransferItem> AddSongs(params string[] names) =>
        TransferPlanner.Add(_player, names.Select(n => _bench.PcFile(n)), "\\MUSIC");

    private void UnplugAndReplug()
    {
        _discovery.Plugged.Clear();
        Assert.Equal(ConnectionChange.Disconnected, _connection.Refresh().Change);
        Player.Replug();
        _discovery.Plugged.Add(() => Player);
        Assert.Equal(ConnectionChange.Connected, _connection.Refresh().Change);
    }

    [Fact]
    public async Task RunsEveryItemInOrder()
    {
        IReadOnlyList<TransferItem> items = AddSongs("A.mp3", "B.mp3");

        QueueSummary summary = await Run(items);

        Assert.Equal(new QueueSummary(QueueOutcome.Completed, 2, 0, 0, 0), summary);
        Assert.All(items, i => Assert.Equal(1.0, i.Progress));
        Assert.Equal(["Upload \\MUSIC\\~tdpart~A.mp3", "Rename \\MUSIC\\~tdpart~A.mp3", "Upload \\MUSIC\\~tdpart~B.mp3", "Rename \\MUSIC\\~tdpart~B.mp3"], Player.Writes);
        Assert.False(_queue.IsRunning);
    }

    [Fact]
    public async Task UnplayableFile_IsRefusedAtOnce_AndTheRestRuns()
    {
        IReadOnlyList<TransferItem> items = AddSongs("A.flac", "B.mp3");
        Assert.Equal(TransferState.Refused, items[0].State);

        QueueSummary summary = await Run(items);

        Assert.Equal(new QueueSummary(QueueOutcome.Completed, 1, 1, 0, 0), summary);
        Assert.DoesNotContain(Player.Writes, w => w.Contains("A.flac", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RefusalWhileRunning_SkipsOnlyThatItem()
    {
        IReadOnlyList<TransferItem> items = AddSongs("Loose.mp3", "B.mp3");

        QueueSummary summary = await Run(items);

        Assert.Equal(TransferState.Refused, items[0].State);
        Assert.Equal(PlayerOperations.NameTaken, items[0].Message);
        Assert.Equal(TransferState.Done, items[1].State);
        Assert.Equal(QueueOutcome.Completed, summary.Outcome);
    }

    [Fact]
    public async Task UnplugMidUpload_StopsTheQueue_AndTheNextConnectRemovesThePartialFile()
    {
        Player.BeforeWrite = (op, path) => Player.UnplugMidUpload |= op == "Upload" && path.EndsWith("B.mp3", StringComparison.Ordinal);
        IReadOnlyList<TransferItem> items = AddSongs("A.mp3", "B.mp3", "C.mp3");

        QueueSummary summary = await Run(items);

        Assert.Equal(new QueueSummary(QueueOutcome.StoppedByFailure, 1, 0, 1, 1), summary);
        Assert.Equal(TransferQueue.DeviceFailed, items[1].Message);
        Assert.Equal(TransferState.NotStarted, items[2].State);
        Assert.Contains("\\MUSIC\\~tdpart~B.mp3", Player.Files);

        UnplugAndReplug();

        Assert.DoesNotContain(Player.Files, f => f.Contains("~tdpart~", StringComparison.Ordinal));
        Assert.Contains("\\MUSIC\\A.mp3", Player.Files);
        Assert.DoesNotContain("\\MUSIC\\B.mp3", Player.Files);
        Assert.DoesNotContain(Player.Writes, w => w.Contains("C.mp3", StringComparison.Ordinal));
        Assert.Single(Player.Writes, w => w == "Upload \\MUSIC\\~tdpart~B.mp3");
    }

    [Fact]
    public async Task UnplugMidDelete_StopsTheQueue_AndTheSongIsStillSafe()
    {
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == "DeleteFile";
        FolderNode loose = _player.Areas[0].Tree!.Children.Single(n => n.Name == "Loose.mp3");
        FolderNode alpha = _player.Areas[0].Tree!.Children.Single(n => n.Name == "alpha");
        TransferItem[] items = [TransferPlanner.Delete(_player, loose), TransferPlanner.Delete(_player, alpha)];

        QueueSummary summary = await Run(items);

        Assert.Equal(new QueueSummary(QueueOutcome.StoppedByFailure, 0, 0, 1, 1), summary);
        UnplugAndReplug();
        Assert.Contains("\\MUSIC\\Loose.mp3", Player.Files);
        Assert.Single(_bench.Trash.List());
    }

    [Fact]
    public async Task UnexpectedError_ShowsAGenericMessage_LogsDetails_AndStops()
    {
        Player.BeforeWrite = (_, _) => throw new InvalidCastException("secret detail");
        IReadOnlyList<TransferItem> items = AddSongs("A.mp3", "B.mp3");

        QueueSummary summary = await Run(items);

        Assert.Equal(QueueOutcome.StoppedByFailure, summary.Outcome);
        Assert.Equal(TransferQueue.UnexpectedFailure, items[0].Message);
        Assert.DoesNotContain("secret", items[0].Message, StringComparison.Ordinal);
        Assert.Equal(TransferState.NotStarted, items[1].State);
        Assert.Contains(_bench.Log.Lines, l => l.StartsWith("ERROR", StringComparison.Ordinal) && l.Contains("A.mp3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stop_FinishesTheCurrentItem_AndMarksTheRestNotStarted()
    {
        Player.BeforeWrite = (op, _) =>
        {
            if (op == "Upload")
            {
                _queue.Stop();
            }
        };
        IReadOnlyList<TransferItem> items = AddSongs("A.mp3", "B.mp3", "C.mp3");

        QueueSummary summary = await Run(items);

        Assert.Equal(new QueueSummary(QueueOutcome.StoppedByUser, 1, 0, 0, 2), summary);
    }

    [Fact]
    public async Task ItemPlannedForAnotherPlayer_Fails()
    {
        TransferItem item = TransferItem.Planned("x", "other-player", (_, _, _) => { });

        QueueSummary summary = await Run([item]);

        Assert.Equal(TransferState.Failed, item.State);
        Assert.Equal(QueueOutcome.StoppedByFailure, summary.Outcome);
    }

    [Fact]
    public async Task NothingIsRetried_AfterAFailure()
    {
        int attempts = 0;
        TransferItem item = TransferItem.Planned("x", _player.Device.Id, (_, _, _) =>
        {
            attempts++;
            throw new Core.Devices.DeviceException("unplugged");
        });

        await Run([item]);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task RenameMoveNewFolderAndRestore_ThroughThePlanner()
    {
        FolderNode loose = _player.Areas[0].Tree!.Children.Single(n => n.Name == "Loose.mp3");
        FolderNode beta = _player.Areas[0].Tree!.Children.Single(n => n.Name == "Beta");
        await Run([
            TransferPlanner.NewFolder(_player, "\\MUSIC", "Gamma"),
            TransferPlanner.Rename(_player, beta, "Beta Band"),
            TransferPlanner.Delete(_player, loose),
        ]);
        DeviceSnapshot reread = _connection.Refresh(reread: true).Snapshot!;
        FolderNode alpha = reread.Areas[0].Tree!.Children.Single(n => n.Name == "alpha");

        QueueSummary summary = await Run([
            TransferPlanner.Move(reread, alpha, "\\MUSIC\\Gamma"),
            TransferPlanner.Restore(reread, _bench.Trash.List().Single()),
        ]);

        Assert.Equal(5, summary.Done);
        Assert.Contains("\\MUSIC\\Gamma\\alpha\\Song.wma", Player.Files);
        Assert.Contains("\\MUSIC\\Beta Band\\Album\\01 - One.mp3", Player.Files);
        Assert.Contains("\\MUSIC\\Loose.mp3", Player.Files);
        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public async Task ClearFinished_ForgetsFinishedItems()
    {
        await Run(AddSongs("A.mp3"));
        _queue.ClearFinished();

        QueueSummary summary = await Run(AddSongs("B.mp3"));

        Assert.Equal(1, summary.Done);
    }

    [Fact]
    public void Summary_Text_NamesWhatWasDoneAndNotStarted()
    {
        string text = new QueueSummary(QueueOutcome.StoppedByFailure, 3, 0, 1, 4).Text;

        Assert.Contains("3 done", text, StringComparison.Ordinal);
        Assert.Contains("1 failed", text, StringComparison.Ordinal);
        Assert.Contains("4 not started", text, StringComparison.Ordinal);
        Assert.Contains("Nothing is retried automatically", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 refused", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(QueueOutcome.Completed, 3, 0, 0, 0, "Finished: 3 done.")]
    [InlineData(QueueOutcome.Completed, 2, 1, 0, 0, "Finished: 2 done, 1 refused.")]
    [InlineData(QueueOutcome.StoppedByUser, 1, 0, 0, 4, "Stopped: 1 done, 4 not started.")]
    [InlineData(QueueOutcome.Completed, 0, 0, 0, 0, "Finished: nothing to do.")]
    [InlineData(QueueOutcome.StoppedByFailure, 0, 0, 1, 0, "The queue stopped after an error. 1 failed. Nothing is retried automatically.")]
    public void Summary_Text_LeavesOutZeroCounts(QueueOutcome outcome, int done, int refused, int failed, int notStarted, string expected) =>
        Assert.Equal(expected, new QueueSummary(outcome, done, refused, failed, notStarted).Text);

    // --- Tag edits through the queue ----------------------------------------------------------------

    [Fact]
    public async Task FolderTagEdit_ChangesEverySong_AndTrashesTheOldCopies()
    {
        FolderNode album = _player.Areas[0].Tree!.Children.Single(c => c.Name == "Beta").Children.Single();
        var edit = new TagEdit(TagFields.Artist | TagFields.Album, new SongTags(string.Empty, "Beta", "Album", null));

        QueueSummary summary = await Run(TransferPlanner.EditTags(_player, album, edit));

        Assert.Equal(2, summary.Done);
        Assert.All(
            ["\\MUSIC\\Beta\\Album\\01 - One.mp3", "\\MUSIC\\Beta\\Album\\02 - Two.mp3"],
            song => Assert.Equal("Beta", FakeTagFiles.TagsOf(Player.Content(song)).Artist));
        Assert.Equal(2, _bench.Trash.List().Count);
    }

    [Fact]
    public async Task FolderTagEdit_DamagedSong_SkipsOnlyThatSong()
    {
        Player.AddFile("\\MUSIC\\Beta\\Album\\01 - One.mp3", FakeTagFiles.Malformed());
        FolderNode album = _player.Areas[0].Tree!.Children.Single(c => c.Name == "Beta").Children.Single();
        var edit = new TagEdit(TagFields.Artist, new SongTags(string.Empty, "Beta", string.Empty, null));

        QueueSummary summary = await Run(TransferPlanner.EditTags(_player, album, edit));

        Assert.Equal(1, summary.Refused);
        Assert.Equal(1, summary.Done);
        Assert.Equal("Beta", FakeTagFiles.TagsOf(Player.Content("\\MUSIC\\Beta\\Album\\02 - Two.mp3")).Artist);
    }
}
