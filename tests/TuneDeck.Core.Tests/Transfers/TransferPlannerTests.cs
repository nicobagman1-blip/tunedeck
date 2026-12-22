using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tags;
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

    // --- Tags -------------------------------------------------------------------------------------

    private static readonly TagEdit ArtistEdit = new(TagFields.Artist, new SongTags(string.Empty, "New", string.Empty, null));

    [Fact]
    public void EditTags_Song_IsOneItem()
    {
        TransferItem item = Assert.Single(TransferPlanner.EditTags(_player, Node("\\MUSIC\\Loose.mp3"), ArtistEdit));

        Assert.Equal("Change tags of \\MUSIC\\Loose.mp3", item.Title);
        Assert.Equal(TransferState.Waiting, item.State);
    }

    [Fact]
    public void EditTags_Folder_IsOneItemPerSongDirectlyInside()
    {
        _bench.Player.AddFile("\\MUSIC\\Beta\\Album\\cover.jpg", 10).AddFile("\\MUSIC\\Beta\\Album\\Disc 2\\01.mp3", 10);
        DeviceSnapshot player = new DeviceBrowser(_bench.Player).Load();

        IReadOnlyList<TransferItem> items = TransferPlanner.EditTags(player, Node(player, "\\MUSIC\\Beta\\Album"), ArtistEdit);

        Assert.Equal(
            ["Change tags of \\MUSIC\\Beta\\Album\\01 - One.mp3", "Change tags of \\MUSIC\\Beta\\Album\\02 - Two.mp3"],
            items.Select(i => i.Title));
    }

    [Fact]
    public void EditTags_FolderWithoutSongs_IsRefused()
    {
        TransferItem item = Assert.Single(TransferPlanner.EditTags(_player, Node("\\MUSIC\\Beta"), ArtistEdit));

        Assert.Equal(TransferPlanner.NoSongsInFolder, item.Message);
    }

    [Fact]
    public void EditTags_Recording_IsRefusedAtOnce()
    {
        TransferItem item = Assert.Single(TransferPlanner.EditTags(_player, Node("\\Record\\FM\\FM001.mp3"), ArtistEdit));

        Assert.Equal(TransferState.Refused, item.State);
        Assert.Equal(TagRules.NotEditable, item.Message);
    }

    [Fact]
    public void AddWithTags_PlansEachFile_WithOrWithoutItsEdit()
    {
        string tagged = _bench.PcFile("Tagged.mp3");
        string plain = _bench.PcFile("Plain.mp3");
        string flac = _bench.PcFile("Lossless.flac");

        IReadOnlyList<TransferItem> items = TransferPlanner.AddWithTags(_player, [(tagged, ArtistEdit), (plain, null), (flac, ArtistEdit)], "\\MUSIC");

        Assert.Equal(
            ["Add Tagged.mp3 to \\MUSIC with new tags", "Add Plain.mp3 to \\MUSIC", "Add Lossless.flac to \\MUSIC"],
            items.Select(i => i.Title));
        Assert.Equal([TransferState.Waiting, TransferState.Waiting, TransferState.Refused], items.Select(i => i.State));
    }

    private FolderNode Node(string path) => Node(_player, path);

    private static FolderNode Node(DeviceSnapshot player, string path) =>
        player.Areas.Select(a => a.Tree).OfType<FolderNode>().Select(t => Find(t, path)).First(n => n is not null)!;

    private static FolderNode? Find(FolderNode node, string path) =>
        string.Equals(node.Path, path, StringComparison.OrdinalIgnoreCase)
            ? node
            : node.Children.Select(c => Find(c, path)).FirstOrDefault(n => n is not null);
}
