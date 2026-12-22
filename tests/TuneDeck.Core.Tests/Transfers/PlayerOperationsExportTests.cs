using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.Core.Tests.Transfers;

/// <summary>Exporting recordings to the PC (Q12): read-only on the player, never overwriting, safe PC paths (T1).</summary>
public sealed class PlayerOperationsExportTests : IDisposable
{
    private const string Recording = "\\Record\\FM\\FM001.mp3";

    private readonly Bench _bench = new();
    private readonly string _chosen;

    public PlayerOperationsExportTests()
    {
        _chosen = Path.Combine(_bench.Root, "Exports");
        Directory.CreateDirectory(_chosen);
        Player.AddFile(Recording, Enumerable.Range(0, 700).Select(i => (byte)(i % 251)).ToArray());
    }

    public void Dispose() => _bench.Dispose();

    private FakeStorage Player => _bench.Player;

    private string[] Exported => Directory.GetFiles(_chosen, "*", SearchOption.AllDirectories);

    [Fact]
    public void Export_CopiesTheRecording_AndOnlyReadsThePlayer()
    {
        var reports = new List<double>();

        string saved = _bench.Ops.Export(Recording, _chosen, [], new Progress(reports));

        Assert.Equal(Path.Combine(_chosen, "FM001.mp3"), saved);
        Assert.Equal(Player.Content(Recording), File.ReadAllBytes(saved));
        Assert.Equal(0, Player.WriteScopesOpened);
        Assert.Empty(Player.Writes);
        Assert.Equal(1, reports[^1]);
    }

    [Fact]
    public void Export_IntoSubfolders_CreatesThemInsideTheChosenFolder()
    {
        string saved = _bench.Ops.Export(Recording, _chosen, ["Record", "FM"], null);

        Assert.Equal(Path.Combine(_chosen, "Record", "FM", "FM001.mp3"), saved);
    }

    [Fact]
    public void Export_NameTakenOnThePc_GetsANumber_AndLeavesThePcFileAlone()
    {
        string mine = Path.Combine(_chosen, "FM001.mp3");
        File.WriteAllText(mine, "my own file");
        File.WriteAllText(Path.Combine(_chosen, "FM001 (2).mp3"), "another");

        string saved = _bench.Ops.Export(Recording, _chosen, [], null);

        Assert.Equal(Path.Combine(_chosen, "FM001 (3).mp3"), saved);
        Assert.Equal("my own file", File.ReadAllText(mine));
        Assert.Equal("another", File.ReadAllText(Path.Combine(_chosen, "FM001 (2).mp3")));
    }

    [Fact]
    public void Export_FolderWithTheFilesName_IsSkippedToo()
    {
        Directory.CreateDirectory(Path.Combine(_chosen, "FM001.mp3"));

        string saved = _bench.Ops.Export(Recording, _chosen, [], null);

        Assert.Equal(Path.Combine(_chosen, "FM001 (2).mp3"), saved);
    }

    [Fact]
    public void Export_EveryNumberTaken_IsRefused_AndNothingIsOverwritten()
    {
        foreach (string name in ExportPaths.Candidates("FM001.mp3"))
        {
            File.WriteAllText(Path.Combine(_chosen, name), "taken");
        }

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Export(Recording, _chosen, [], null));

        Assert.Equal(PlayerOperations.PcNamesTaken, ex.Message);
        Assert.All(Exported, f => Assert.Equal("taken", File.ReadAllText(f)));
    }

    [Fact]
    public void Export_UnplugMidCopy_RemovesTheUnfinishedCopy()
    {
        Player.UnplugMidRead = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.Export(Recording, _chosen, [], null));

        Assert.Empty(Exported);
    }

    [Fact]
    public void Export_CopyShorterThanThePlayerSays_IsRemovedAndReported()
    {
        Player.ReadsShort = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.Export(Recording, _chosen, [], null));

        Assert.Empty(Exported);
    }

    [Fact]
    public void Export_UnplugMidCopy_DoesNotTouchAnExistingFileOfThatName()
    {
        string mine = Path.Combine(_chosen, "FM001.mp3");
        File.WriteAllText(mine, "my own file");
        Player.UnplugMidRead = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.Export(Recording, _chosen, [], null));

        Assert.Equal([mine], Exported);
        Assert.Equal("my own file", File.ReadAllText(mine));
    }

    [Theory]
    [InlineData("\\MUSIC\\Loose.mp3")]
    [InlineData("\\AudioBooks\\Book.mp3")]
    [InlineData("\\capability_00.xml")]
    [InlineData("\\Record")]
    [InlineData("\\Record\\..\\MUSIC\\Loose.mp3")]
    public void Export_AnythingButARecording_IsRefused(string path)
    {
        Player.AddFile("\\AudioBooks\\Book.mp3", 100);

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Export(path, _chosen, [], null));

        Assert.Empty(Exported);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a\\..\\..")]
    [InlineData("C:\\Windows")]
    [InlineData("x/y")]
    public void Export_TraversalFolderNames_AreRefused_AndNothingIsWritten(string folder)
    {
        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Export(Recording, _chosen, [folder], null));

        Assert.Equal(ExportPaths.UnsafeName, ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(_bench.Root, "FM001*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Export_ChosenFolderGone_IsRefused()
    {
        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Export(Recording, Path.Combine(_bench.Root, "gone"), [], null));

        Assert.Equal(PlayerOperations.PcFolderMissing, ex.Message);
    }

    [Fact]
    public void Export_RelativeChosenFolder_IsRefused() =>
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Export(Recording, "Exports", [], null));

    [Fact]
    public void Export_RecordingGoneFromThePlayer_IsRefused()
    {
        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Export("\\Record\\FM\\Gone.mp3", _chosen, [], null));

        Assert.Equal(PlayerOperations.NotOnPlayer, ex.Message);
    }

    [Fact]
    public void Export_LogsTheDevicePathAndName_ButNoPcPath()
    {
        _bench.Ops.Export(Recording, _chosen, [], null);

        Assert.Contains(_bench.Log.Lines, l => l.Contains(Recording, StringComparison.Ordinal));
        Assert.DoesNotContain(_bench.Log.Lines, l => l.Contains(_bench.Root, StringComparison.OrdinalIgnoreCase));
    }

    // --- Planning ----------------------------------------------------------------------------------

    [Fact]
    public async Task Plan_Folder_OneItemPerFile_KeepingItsSubfolders()
    {
        Player.AddFile("\\Record\\Voice\\VOICE001.mp3", 300);
        DeviceSnapshot snapshot = new DeviceBrowser(Player).Load();
        FolderNode record = snapshot.Areas[2].Tree!;

        IReadOnlyList<TransferItem> items = await Run(TransferPlanner.Export(snapshot, record, _chosen));

        Assert.All(items, i => Assert.Equal(TransferState.Done, i.State));
        Assert.Equal(
            [Path.Combine(_chosen, "Record", "FM", "FM001.mp3"), Path.Combine(_chosen, "Record", "Voice", "VOICE001.mp3")],
            Exported.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Empty(Player.Writes);
    }

    [Fact]
    public async Task Plan_File_GoesStraightIntoTheChosenFolder()
    {
        DeviceSnapshot snapshot = new DeviceBrowser(Player).Load();
        FolderNode file = snapshot.Areas[2].Tree!.Children.Single(c => c.Name == "FM").Children.Single();

        TransferItem item = Assert.Single(await Run(TransferPlanner.Export(snapshot, file, _chosen)));

        Assert.Equal([Path.Combine(_chosen, "FM001.mp3")], Exported);
        Assert.Equal("Export \\Record\\FM\\FM001.mp3 to the PC", item.Title);
    }

    [Fact]
    public void Plan_EmptyFolder_IsRefused()
    {
        DeviceSnapshot snapshot = new DeviceBrowser(Player).Load();
        FolderNode voice = snapshot.Areas[2].Tree!.Children.Single(c => c.Name == "Voice");

        TransferItem item = Assert.Single(TransferPlanner.Export(snapshot, voice, _chosen));

        Assert.Equal(TransferPlanner.NothingToExport, item.Message);
    }

    [Fact]
    public void Plan_MusicSong_IsRefusedAtOnce()
    {
        DeviceSnapshot snapshot = new DeviceBrowser(Player).Load();
        FolderNode song = snapshot.Areas[0].Tree!.Children.Single(c => c.Name == "Loose.mp3");

        TransferItem item = Assert.Single(TransferPlanner.Export(snapshot, song, _chosen));

        Assert.Equal(TransferRules.ExportOnlyRecordings, item.Message);
    }

    [Fact]
    public void Plan_MissingPcFolder_IsRefusedAtOnce()
    {
        DeviceSnapshot snapshot = new DeviceBrowser(Player).Load();

        TransferItem item = Assert.Single(TransferPlanner.Export(snapshot, snapshot.Areas[2].Tree!, Path.Combine(_bench.Root, "gone")));

        Assert.Equal(PlayerOperations.PcFolderMissing, item.Message);
    }

    [Fact]
    public async Task Plan_UnplugMidFolder_StopsTheQueue_AndLeavesNoUnfinishedCopy()
    {
        Player.AddFile("\\Record\\Voice\\VOICE001.mp3", 300);
        DeviceSnapshot snapshot = new DeviceBrowser(Player).Load();
        Player.UnplugMidRead = true;

        IReadOnlyList<TransferItem> items = await Run(TransferPlanner.Export(snapshot, snapshot.Areas[2].Tree!, _chosen));

        Assert.Equal([TransferState.Failed, TransferState.NotStarted], items.Select(i => i.State));
        Assert.Empty(Exported);
    }

    private async Task<IReadOnlyList<TransferItem>> Run(IReadOnlyList<TransferItem> items)
    {
        using var queue = new TransferQueue(
            new DirectSession(_bench),
            (storage, capability) => new PlayerOperations(storage, capability, _bench.Trash, _bench.Staging, _bench.Tags, _bench.Log),
            _bench.Log);
        queue.Enqueue(items);
        await queue.Completion;
        return items;
    }

    // The fake player handed straight to the queue, without connection tracking.
    private sealed class DirectSession(Bench bench) : IPlayerSession
    {
        public void Use(string deviceId, Action<IDeviceStorage, DeviceCapability> action) => action(bench.Player, bench.Capability);
    }

    private sealed class Progress(List<double> reports) : IProgress<double>
    {
        public void Report(double value) => reports.Add(value);
    }
}
