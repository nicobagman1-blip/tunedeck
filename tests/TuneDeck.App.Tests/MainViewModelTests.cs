using TuneDeck.App.ViewModels;
using TuneDeck.Core.Arrange;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.App.Tests;

/// <summary>
/// The main window's logic end to end over a fake Walkman: what a person checked by hand before (Q19).
/// Each test runs on its own UI thread, as the app does.
/// </summary>
public sealed class MainViewModelTests
{
    private const string Noisy = "\\MUSIC\\Downloads\\Ed Sheeran - Perfect (Official Video).mp3";
    private const string Tidied = "\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3";
    private const string Other = "\\MUSIC\\Downloads\\Adele - Hello [Lyrics].mp3";
    private const string Unknown = "\\MUSIC\\Downloads\\Night Wish Lagoon.mp3";

    private static FakeStorage Player(params string[] songs)
    {
        FakeStorage player = new FakeStorage()
            .AddFile("\\capability_00.xml", Players.Nwz172fCapability)
            .AddFolder("\\AudioBooks")
            .AddFolder("\\Record");
        foreach (string song in songs)
        {
            player.AddFile(song, FakeTagFiles.Song(SongTags.Empty));
        }

        return player;
    }

    [Fact]
    public void Connect_ShowsTheTabsAndTheDevicePage() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player(Noisy, Unknown));

        await app.ViewModel.RefreshAsync();

        Assert.True(app.ViewModel.IsConnected);
        Assert.Contains("WALKMAN NWZ-B172F", app.ViewModel.Title, StringComparison.Ordinal);
        Assert.Equal(["Music (2)", "Audiobooks (0)", "Recordings (0)"], app.ViewModel.Areas.Select(a => a.Header));
        Assert.True(app.Music.HasTags);
        Assert.False(app.ViewModel.Areas[2].CanAdd);
        Assert.NotNull(app.ViewModel.Device);
    });

    [Fact]
    public void NoPlayer_ShowsTheEmptyState() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        app.Discovery.Plugged.Clear();

        await app.ViewModel.RefreshAsync();

        Assert.True(app.ViewModel.ShowEmptyState);
        Assert.Empty(app.ViewModel.Areas);
        Assert.False(app.ViewModel.CanOpenLog);
    });

    [Fact]
    public void ReadError_OffersTryAgainAndTheLogFolder() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player());
        app.Discovery.ListFails = true;

        await app.ViewModel.RefreshAsync();

        Assert.True(app.ViewModel.ShowEmptyState);
        Assert.True(app.ViewModel.CanRetry);
        Assert.True(app.ViewModel.CanOpenLog);

        app.Discovery.ListFails = false;
        await app.ViewModel.RefreshAsync();

        Assert.True(app.ViewModel.IsConnected);
        Assert.False(app.ViewModel.CanOpenLog);
    });

    [Fact]
    public void Trash_RestoreNeedsASelection_AndRestoresOnlyIt() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player(Noisy, Other));
        await app.ViewModel.RefreshAsync();
        app.ViewModel.Delete(app.Music.Root!.Find(Noisy)!);
        await app.Settle();
        app.ViewModel.Delete(app.Music.Root!.Find(Other)!);
        await app.Settle();
        TrashViewModel trash = app.ViewModel.Trash;

        Assert.Equal(2, trash.Entries.Count);
        Assert.False(trash.HasSelection);

        trash.Select([trash.Entries.Single(e => e.OriginalPath == Other)]);
        Assert.True(trash.HasSelection);

        app.ViewModel.Restore(trash.Selection);
        await app.Settle();

        Assert.Contains(Other, app.Player.Files);
        Assert.DoesNotContain(Noisy, app.Player.Files);
        Assert.Equal(Noisy, Assert.Single(trash.Entries).OriginalPath);
        Assert.False(trash.HasSelection);
    });

    [Fact]
    public void TidyUp_ScanPreviewApply_ChangesOnlyTheTickedSongs() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player(Noisy, Other, Unknown));
        await app.ViewModel.RefreshAsync();
        var root = app.Music.Root!;

        using TidyViewModel tidy = app.ViewModel.StartTidy(root.Node, root.Node)!;
        await tidy.ScanAsync();
        TidyPreview preview = tidy.Preview!;

        Assert.Equal("the whole Music tab", tidy.ScopeText);
        Assert.Equal([Other, Noisy], preview.Rows.Select(r => r.OldPath).Order(StringComparer.Ordinal));
        Assert.Equal(Unknown, Assert.Single(preview.Left).Path);
        Assert.Empty(app.Player.Writes);

        preview.Rows.Single(r => r.OldPath == Other).IsChosen = false;
        app.ViewModel.ApplyTidy(preview.ChosenChanges, preview.ChosenFolders);
        await app.Settle();

        Assert.Equal(new SongTags("Perfect", "Ed Sheeran", string.Empty, null), FakeTagFiles.TagsOf(app.Player.Content(Tidied)));
        Assert.DoesNotContain(Noisy, app.Player.Files);
        Assert.Contains(Other, app.Player.Files);
        Assert.Contains(Unknown, app.Player.Files);
        Assert.DoesNotContain(app.Player.Files, f => f.Contains(PartialFiles.Prefix, StringComparison.Ordinal));
        Assert.Contains(app.Music.Items, n => n.Name == "Ed Sheeran");
        Assert.All(app.ViewModel.Transfers, t => Assert.Equal(TransferState.Done, t.State));
    });

    [Fact]
    public void TidyUp_AFolder_RemovesTheFolderOnceItIsEmpty() => UiThread.Run(async () =>
    {
        const string inbox = "\\MUSIC\\Inbox\\Ed Sheeran - Perfect (Official Video).mp3";
        using var app = new AppBench(Player(inbox));
        await app.ViewModel.RefreshAsync();
        var root = app.Music.Root!;
        var folder = app.Music.Items.Single(n => n.Name == "Inbox");

        using TidyViewModel tidy = app.ViewModel.StartTidy(root.Node, folder.Node)!;
        await tidy.ScanAsync();
        TidyPreview preview = tidy.Preview!;
        Assert.Equal("\\MUSIC\\Inbox", Assert.Single(preview.Folders).Path.TrimEnd('\\'));

        app.ViewModel.ApplyTidy(preview.ChosenChanges, preview.ChosenFolders);
        await app.Settle();

        Assert.Contains(Tidied, app.Player.Files);
        Assert.DoesNotContain(app.Music.Items, n => n.Name == "Inbox");
    });

    [Fact]
    public void UnplugDuringTidy_StopsTheQueue_AndEverySongIsOnThePlayerOrInTheTrash() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player(Noisy, Other));
        await app.ViewModel.RefreshAsync();
        var root = app.Music.Root!;
        using TidyViewModel tidy = app.ViewModel.StartTidy(root.Node, root.Node)!;
        await tidy.ScanAsync();

        app.Player.UnplugMidUpload = true;
        app.ViewModel.ApplyTidy(tidy.Preview!.ChosenChanges, tidy.Preview.ChosenFolders);
        await app.Settle();

        Assert.Contains(app.ViewModel.Transfers, t => t.State == TransferState.Failed && t.Message == TransferQueue.DeviceFailed);
        Assert.False(app.ViewModel.IsConnected);

        app.Player.Replug();
        await app.ViewModel.RefreshAsync(reread: true);

        Assert.True(app.ViewModel.IsConnected);
        Assert.DoesNotContain(app.Player.Files, f => f.Contains(PartialFiles.Prefix, StringComparison.Ordinal));
        string[] trashed = [.. app.Trash.List().Select(e => e.OriginalPath)];
        Assert.True(app.Player.Files.Contains(Noisy) || (app.Player.Files.Contains(Tidied) && trashed.Contains(Noisy)), "The first song is lost.");
        Assert.Contains(Other, app.Player.Files);
    });

    [Fact]
    public void SelectingASong_ShowsItsTags_AndSavingWritesThem() => UiThread.Run(async () =>
    {
        const string song = "\\MUSIC\\Song.mp3";
        FakeStorage player = Player();
        player.AddFile(song, FakeTagFiles.Song(new SongTags("Old", "Artist", string.Empty, null)));
        using var app = new AppBench(player);
        await app.ViewModel.RefreshAsync();

        app.Music.Selected = app.Music.Items.Single(n => n.Name == "Song.mp3");
        TagPanelViewModel tags = app.Music.Tags!;
        await UiThread.Until(() => tags.Mode == TagPanelMode.Song, "the tags are shown");
        Assert.Equal("Old", tags.Title);

        tags.Title = "New";
        Assert.True(tags.CanSave);
        tags.Save();
        await app.Settle();

        Assert.Equal("New", FakeTagFiles.TagsOf(app.Player.Content(song)).Title);
        Assert.Equal(song, Assert.Single(app.Trash.List()).OriginalPath);
    });

    [Fact]
    public void UnplugWhileReadingTags_ShowsAMessage_NotAnError() => UiThread.Run(async () =>
    {
        using var app = new AppBench(Player(Noisy));
        await app.ViewModel.RefreshAsync();
        app.Player.UnplugMidRead = true;

        app.Music.Selected = app.Music.Items.Single(n => n.Name == "Downloads").Children.Single();
        TagPanelViewModel tags = app.Music.Tags!;
        await UiThread.Until(() => tags.Mode == TagPanelMode.Message, "a message is shown");

        Assert.Equal(TransferQueue.DeviceFailed, tags.Message);
    });
}
