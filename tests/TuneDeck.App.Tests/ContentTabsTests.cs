using System.IO;
using TuneDeck.App.ViewModels;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.App.Tests;

/// <summary>The Audiobooks and Recordings tabs and the Device page warnings (Q4, Q12), over a fake Walkman.</summary>
public sealed class ContentTabsTests
{
    private const string Recording = "\\Record\\FM\\FM001.mp3";
    private const string Book = "\\AudioBooks\\Book\\01.mp3";

    private static FakeStorage Player() =>
        new FakeStorage()
            .AddFile("\\capability_00.xml", Players.Nwz172fCapability)
            .AddFile("\\MUSIC\\Song.mp3", FakeTagFiles.Song(SongTags.Empty))
            .AddFile(Book, FakeTagFiles.Song(new SongTags("Chapter 1", "Author", "Book", 1)))
            .AddFile(Recording, 700)
            .AddFolder("\\Record\\Voice");

    // --- Recordings -----------------------------------------------------------------------------------

    [Fact]
    public void Recordings_OffersExportAndDelete_ButNoAddingTagsOrTidyUp() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();

        AreaViewModel tab = app.Recordings;

        Assert.Equal(AreaKind.Recordings, tab.Kind);
        Assert.True(tab.OffersExport);
        Assert.False(tab.AllowsAdding);
        Assert.False(tab.CanAdd);
        Assert.False(tab.HasTags);
        Assert.False(tab.OffersTidy);
        Assert.False(app.Music.OffersExport);
        Assert.False(app.Audiobooks.OffersExport);
    });

    [Fact]
    public void Recordings_ExportSelected_CopiesItToThePc_AndOnlyReadsThePlayer() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();
        string pc = app.PcFolder("Exports");
        app.Recordings.Selected = app.Recordings.Root!.Find(Recording);

        app.ViewModel.Export(app.Recordings.ExportScope!, pc);
        await app.Settle();

        Assert.Equal(app.Player.Content(Recording), File.ReadAllBytes(Path.Combine(pc, "FM001.mp3")));
        Assert.Empty(app.Player.Writes);
        Assert.Equal(TransferState.Done, Assert.Single(app.ViewModel.Transfers).State);
    });

    [Fact]
    public void Recordings_ExportWithNothingSelected_CopiesTheWholeTab_AndNumbersATakenName() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();
        string pc = app.PcFolder("Exports");
        Directory.CreateDirectory(Path.Combine(pc, "Record", "FM"));
        File.WriteAllText(Path.Combine(pc, "Record", "FM", "FM001.mp3"), "mine");

        Assert.Same(app.Recordings.Root, app.Recordings.ExportScope);
        app.ViewModel.Export(app.Recordings.ExportScope!, pc);
        await app.Settle();

        Assert.Equal("mine", File.ReadAllText(Path.Combine(pc, "Record", "FM", "FM001.mp3")));
        Assert.True(File.Exists(Path.Combine(pc, "Record", "FM", "FM001 (2).mp3")));
    });

    [Fact]
    public void Recordings_Delete_GoesToTheTrash() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();

        app.ViewModel.Delete(app.Recordings.Root!.Find(Recording)!);
        await app.Settle();

        Assert.DoesNotContain(Recording, app.Player.Files);
        Assert.Equal(Recording, Assert.Single(app.Trash.List()).OriginalPath);
        Assert.Equal("Recordings (0)", app.Recordings.Header);
    });

    [Fact]
    public void Recordings_AddingIsRefused() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();

        app.ViewModel.Add([app.PcFile("New.mp3")], "\\Record\\FM");

        TransferItem item = Assert.Single(app.ViewModel.Transfers);
        Assert.Equal(TransferRules.AddOnlyToMusic, item.Message);
        Assert.Empty(app.Player.Writes);
    });

    [Fact]
    public void Recordings_UnplugMidExport_StopsTheQueue_AndLeavesNoUnfinishedFile() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();
        string pc = app.PcFolder("Exports");
        app.Player.UnplugMidRead = true;

        app.ViewModel.Export(app.Recordings.Root!, pc);
        await app.Settle();

        Assert.Equal(TransferQueue.DeviceFailed, Assert.Single(app.ViewModel.Transfers).Message);
        Assert.Empty(Directory.GetFiles(pc, "*", SearchOption.AllDirectories));
    });

    // --- Audiobooks -----------------------------------------------------------------------------------

    [Fact]
    public void Audiobooks_TagPanelReadsAndSaves() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();
        Assert.Equal(AreaKind.Audiobooks, app.Audiobooks.Kind);
        Assert.False(app.Audiobooks.OffersTidy);
        Assert.True(app.Audiobooks.CanAdd);

        app.Audiobooks.Selected = app.Audiobooks.Root!.Find(Book);
        TagPanelViewModel tags = app.Audiobooks.Tags!;
        await UiThread.Until(() => tags.Mode == TagPanelMode.Song, "the tags are shown");
        Assert.Equal("Chapter 1", tags.Title);

        tags.Title = "Chapter One";
        tags.Save();
        await app.Settle();

        Assert.Equal(new SongTags("Chapter One", "Author", "Book", 1), FakeTagFiles.TagsOf(app.Player.Content(Book)));
        Assert.Equal(Book, Assert.Single(app.Trash.List()).OriginalPath);
    });

    [Fact]
    public void Audiobooks_AddRenameMoveDelete_KeepWorking() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();

        app.ViewModel.NewFolder("\\AudioBooks", "Other");
        app.ViewModel.Add([app.PcFile("02.mp3")], "\\AudioBooks\\Book");
        await app.Settle();
        app.ViewModel.Rename(app.Audiobooks.Root!.Find("\\AudioBooks\\Book\\02.mp3")!, "Two.mp3");
        await app.Settle();
        app.ViewModel.Move(app.Audiobooks.Root!.Find("\\AudioBooks\\Book\\Two.mp3")!, "\\AudioBooks\\Other");
        await app.Settle();
        app.ViewModel.Delete(app.Audiobooks.Root!.Find(Book)!);
        await app.Settle();

        Assert.All(app.ViewModel.Transfers, t => Assert.Equal(TransferState.Done, t.State));
        Assert.Contains("\\AudioBooks\\Other\\Two.mp3", app.Player.Files);
        Assert.DoesNotContain(Book, app.Player.Files);
        Assert.Equal("Audiobooks (1)", app.Audiobooks.Header);
    });

    // --- Device page ----------------------------------------------------------------------------------

    [Fact]
    public void DevicePage_TidyPlayer_HasNoWarnings() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();

        DeviceViewModel device = app.ViewModel.Device!;

        Assert.False(device.HasWarnings);
        Assert.Equal("Device", device.Header);
        Assert.StartsWith("Every file can be played", device.WarningSummary, StringComparison.Ordinal);
    });

    [Fact]
    public void DevicePage_ListsUnplayableAndTooDeepFiles_AndShowJumpsToThem() => UiThread.Run(async () =>
    {
        const string cover = "\\MUSIC\\Band\\cover.jpg";
        const string deep = "\\AudioBooks\\1\\2\\3\\4\\5\\6\\7\\deep.mp3";
        FakeStorage player = Player().AddFile(cover).AddFile(deep);
        using var app = new AppBench(player);
        await app.ViewModel.RefreshAsync();
        DeviceViewModel device = app.ViewModel.Device!;
        app.ViewModel.SelectedTab = 4;

        Assert.Equal("Device (2)", device.Header);
        Assert.Equal([cover, deep], device.Warnings.Select(w => w.Path));

        Assert.True(app.ViewModel.Reveal(device.Warnings[1]));

        Assert.Equal(1, app.ViewModel.SelectedTab);
        NodeViewModel shown = app.Audiobooks.Selected!;
        Assert.Equal(deep, shown.Path);
        Assert.True(shown.IsSelected);
        Assert.True(app.Audiobooks.Root!.Find("\\AudioBooks\\1\\2\\3\\4\\5\\6\\7")!.IsExpanded);

        Assert.True(app.ViewModel.Reveal(device.Warnings[0]));

        Assert.Equal(0, app.ViewModel.SelectedTab);
        Assert.Equal(cover, app.Music.Selected!.Path);
    });

    [Fact]
    public void DevicePage_ShowForAnEntryThatHasGone_SaysSo() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        await app.ViewModel.RefreshAsync();
        app.ViewModel.SelectedTab = 4;

        bool shown = app.ViewModel.Reveal(new PlayerWarning("Music", "\\MUSIC\\Gone.jpg", false, WarningKinds.Unplayable, "x"));

        Assert.False(shown);
        Assert.Equal(4, app.ViewModel.SelectedTab);
    });
}
