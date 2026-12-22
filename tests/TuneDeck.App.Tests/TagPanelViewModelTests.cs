using TuneDeck.App.ViewModels;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;

namespace TuneDeck.App.Tests;

/// <summary>The tag panel: what it shows for each kind of selection, and what saving queues.</summary>
public sealed class TagPanelViewModelTests
{
    private static readonly SongTags Loaded = new("Title", "Artist", "Album", 3);

    private readonly List<(FolderNode Node, TagEdit Edit)> _saved = [];

    private static FolderNode Song(string name) => new(name, "\\MUSIC\\" + name, false, 10, []);

    private static FolderNode Folder(params FolderNode[] children) => new("Folder", "\\MUSIC\\Folder", true, 0, children);

    private TagPanelViewModel Panel(TagReadResult? result = null) =>
        new((_, _) => Task.FromResult(result ?? new TagReadResult(Loaded, null)), (node, edit) => _saved.Add((node, edit)));

    [Fact]
    public async Task NothingSelected_ShowsTheHint()
    {
        TagPanelViewModel panel = Panel();

        await panel.ShowAsync(null);

        Assert.Equal(TagPanelMode.Hint, panel.Mode);
        Assert.False(panel.CanSave);
    }

    [Fact]
    public async Task AFileThatIsNotASong_SaysWhy()
    {
        TagPanelViewModel panel = Panel();

        await panel.ShowAsync(Song("cover.jpg"));

        Assert.Equal(TagPanelMode.Message, panel.Mode);
        Assert.Equal(TagRules.NotEditable, panel.Message);
    }

    [Fact]
    public async Task ASong_ShowsItsTags_AndSavesOnlyAChange()
    {
        TagPanelViewModel panel = Panel();
        FolderNode song = Song("a.mp3");

        await panel.ShowAsync(song);
        Assert.Equal(TagPanelMode.Song, panel.Mode);
        Assert.Equal("3", panel.TrackNumber);
        Assert.False(panel.CanSave);

        panel.Title = "  New title ";
        panel.Save();

        (FolderNode node, TagEdit edit) = Assert.Single(_saved);
        Assert.Same(song, node);
        Assert.Equal(new TagEdit(TagFields.All, Loaded with { Title = "New title" }), edit);
        Assert.Equal(TagPanelMode.Message, panel.Mode);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("1000")]
    public async Task ABadTrackNumber_CantBeSaved(string track)
    {
        TagPanelViewModel panel = Panel();
        await panel.ShowAsync(Song("a.mp3"));

        panel.TrackNumber = track;
        panel.Save();

        Assert.NotNull(panel.TrackError);
        Assert.False(panel.CanSave);
        Assert.Empty(_saved);
    }

    [Fact]
    public async Task AFolder_SetsOnlyTheFieldsFilledIn()
    {
        TagPanelViewModel panel = Panel();
        FolderNode folder = Folder(Song("a.mp3"), Song("b.wma"), Song("c.jpg"));

        await panel.ShowAsync(folder);
        Assert.Equal(TagPanelMode.Folder, panel.Mode);
        Assert.Equal("Apply to 2 songs", panel.SaveText);

        panel.Artist = "Band";
        panel.Save();

        TagEdit edit = Assert.Single(_saved).Edit;
        Assert.Equal(TagFields.Artist, edit.Fields);
        Assert.Equal("Band", edit.Values.Artist);
    }

    [Fact]
    public async Task AFolderWithoutSongs_SaysSo()
    {
        TagPanelViewModel panel = Panel();

        await panel.ShowAsync(Folder(Song("c.jpg")));

        Assert.Equal(TransferPlanner.NoSongsInFolder, panel.Message);
    }

    [Fact]
    public async Task AReadProblem_IsShown()
    {
        TagPanelViewModel panel = Panel(new TagReadResult(null, "Too large to read."));

        await panel.ShowAsync(Song("a.mp3"));

        Assert.Equal(TagPanelMode.Message, panel.Mode);
        Assert.Equal("Too large to read.", panel.Message);
    }

    [Fact]
    public async Task MovingOnBeforeTheReadEnds_ShowsOnlyTheNewSelection()
    {
        var first = new TaskCompletionSource<TagReadResult>();
        FolderNode slow = Song("slow.mp3");
        var panel = new TagPanelViewModel(
            (node, _) => node == slow ? first.Task : Task.FromResult(new TagReadResult(Loaded, null)),
            (_, _) => { });

        Task stale = panel.ShowAsync(slow);
        await panel.ShowAsync(Song("b.mp3"));
        first.SetResult(new TagReadResult(new SongTags("Stale", string.Empty, string.Empty, null), null));
        await stale;

        Assert.Equal("b.mp3", panel.Heading);
        Assert.Equal("Title", panel.Title);
    }
}
