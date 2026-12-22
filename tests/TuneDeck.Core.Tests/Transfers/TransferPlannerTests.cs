using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tests.Fakes;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Transfers;

public sealed class TransferPlannerTests : IDisposable
{
    private readonly Bench _bench = new();
    private readonly DeviceSnapshot _player;

    public TransferPlannerTests() => _player = new DeviceBrowser(_bench.Player).Load();

    public void Dispose() => _bench.Dispose();

    [Fact]
    public void Add_DroppedFolder_KeepsItsStructure_AndSkipsHiddenFiles()
    {
        string album = Path.GetDirectoryName(_bench.PcFile(Path.Combine("Band", "Album", "01.mp3")))!;
        _bench.PcFile(Path.Combine("Band", "Album", "02.mp3"));
        string hidden = _bench.PcFile(Path.Combine("Band", "Album", "desktop.ini"));
        File.SetAttributes(hidden, FileAttributes.Hidden);
        _bench.PcFile(Path.Combine("Band", "Album", "cover.jpg"));

        IReadOnlyList<TransferItem> items = TransferPlanner.Add(_player, [Path.GetDirectoryName(album)!], "\\MUSIC");

        Assert.Equal(
            ["Add 01.mp3 to \\MUSIC\\Band\\Album", "Add 02.mp3 to \\MUSIC\\Band\\Album", "Add cover.jpg to \\MUSIC\\Band\\Album"],
            items.Select(i => i.Title));
        Assert.Equal(TransferState.Refused, items[2].State);
    }

    [Fact]
    public void Add_MissingPath_IsRefused()
    {
        TransferItem item = Assert.Single(TransferPlanner.Add(_player, [Path.Combine(_bench.Root, "nope.mp3")], "\\MUSIC"));

        Assert.Equal(TransferPlanner.LocalMissing, item.Message);
    }

    [Fact]
    public void Delete_ContentFolder_IsRefusedAtOnce() =>
        Assert.Equal(TransferState.Refused, TransferPlanner.Delete(_player, _player.Areas[0].Tree!).State);

    [Fact]
    public void LevelsInside_CountsNestedFolders()
    {
        FolderNode beta = _player.Areas[0].Tree!.Children.Single(n => n.Name == "Beta");

        Assert.Equal(1, TransferPlanner.LevelsInside(beta));
        Assert.Equal(0, TransferPlanner.LevelsInside(beta.Children.Single()));
    }
}
