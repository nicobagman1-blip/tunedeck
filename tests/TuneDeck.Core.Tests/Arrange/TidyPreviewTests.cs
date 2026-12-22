using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Tags;
using TuneDeck.TestSupport;

namespace TuneDeck.Core.Tests.Arrange;

/// <summary>The preview (Q9): every change ticked at first, nothing applied unless chosen, emptied folders follow the ticks.</summary>
public sealed class TidyPreviewTests
{
    private readonly FakeStorage _player = new FakeStorage()
        .AddFile("\\capability_00.xml", Players.Nwz172fCapability)
        .AddFile("\\MUSIC\\Old\\Ed Sheeran - Perfect (Official Video).mp3", 10)
        .AddFile("\\MUSIC\\Old\\Autoheart - Baby Bird.mp3", 10)
        .AddFile("\\MUSIC\\Other\\Band - Song.mp3", 10)
        .AddFile("\\MUSIC\\No Artist.mp3", 10);

    private TidyPreview Preview(TidyOptions options = TidyOptions.Both)
    {
        var browser = new DeviceBrowser(_player);
        FolderNode tree = browser.BuildTree("\\MUSIC")!;
        IReadOnlyList<ScannedSong> scanned = TidyScan.Read(TidyPlanner.FilesIn(tree), _ => SongTags.Empty, null, CancellationToken.None);
        return new TidyPreview(browser.ReadCapability(), tree, scanned, options);
    }

    private static TidyPreviewRow Row(TidyPreview preview, string fragment) =>
        preview.Rows.Single(r => r.Change.Path.Contains(fragment, StringComparison.Ordinal));

    [Fact]
    public void StartsWithEveryChangeAndEmptiedFolderTicked()
    {
        TidyPreview preview = Preview();

        Assert.Equal(3, preview.Rows.Count);
        Assert.All(preview.Rows, r => Assert.True(r.IsChosen));
        Assert.Equal(["\\MUSIC\\Old", "\\MUSIC\\Other"], preview.Folders.Select(f => f.Path));
        Assert.All(preview.Folders, f => Assert.True(f.IsChosen));
        Assert.Equal(3, preview.ChosenChanges.Count);
        Assert.Equal(TidyPlanner.NoArtist, Assert.Single(preview.Left).Reason);
    }

    [Fact]
    public void Summary_CountsInWords()
    {
        TidyPreview preview = Preview();

        Assert.Equal("3 of 3 changes ticked, 2 empty folders to remove, 1 song left unchanged, 0 already tidy.", preview.Summary);

        Row(preview, "Baby Bird").IsChosen = false;
        Row(preview, "Perfect").IsChosen = false;

        Assert.Equal("1 of 3 changes ticked, 1 empty folder to remove, 1 song left unchanged, 0 already tidy.", preview.Summary);
    }

    [Fact]
    public void Untick_ASong_DropsItAndTheFolderItKeepsFull()
    {
        TidyPreview preview = Preview();
        var raised = new List<string?>();
        preview.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Row(preview, "Baby Bird").IsChosen = false;

        Assert.DoesNotContain(preview.ChosenChanges, c => c.Path.Contains("Baby Bird", StringComparison.Ordinal));
        Assert.Equal(["\\MUSIC\\Other"], preview.Folders.Select(f => f.Path));
        Assert.Equal(["\\MUSIC\\Other"], preview.ChosenFolders);
        Assert.Contains(nameof(TidyPreview.Folders), raised);
        Assert.Contains(nameof(TidyPreview.Summary), raised);
    }

    [Fact]
    public void Retick_BringsTheFolderBack_KeepingAFolderUntickedByTheUser()
    {
        TidyPreview preview = Preview();
        preview.Folders.Single(f => f.Path == "\\MUSIC\\Other").IsChosen = false;
        Row(preview, "Baby Bird").IsChosen = false;

        Row(preview, "Baby Bird").IsChosen = true;

        Assert.Equal(["\\MUSIC\\Old"], preview.ChosenFolders);
        Assert.False(preview.Folders.Single(f => f.Path == "\\MUSIC\\Other").IsChosen);
    }

    [Fact]
    public void UntickEverything_LeavesNothingToApply()
    {
        TidyPreview preview = Preview();

        preview.ChooseAll(false);

        Assert.Empty(preview.ChosenChanges);
        Assert.Empty(preview.ChosenFolders);
        Assert.Empty(preview.Folders);
        Assert.False(preview.HasChosen);

        preview.ChooseAll(true);

        Assert.Equal(3, preview.ChosenChanges.Count);
        Assert.True(preview.HasChosen);
    }

    [Fact]
    public void ChangingOptions_ReplansWithoutRescanning_AndTicksEverythingAgain()
    {
        TidyPreview preview = Preview();
        Row(preview, "Baby Bird").IsChosen = false;

        preview.Options = TidyOptions.CleanUp;

        Assert.Equal(TidyOptions.CleanUp, preview.Options);
        Assert.Contains(preview.Rows, r => r.Change.NewPath == "\\MUSIC\\Old\\Ed Sheeran - Perfect.mp3");
        Assert.All(preview.Rows, r => Assert.True(r.IsChosen));
        Assert.Empty(preview.Folders);
    }

    [Fact]
    public void NoOptions_PlansNothing()
    {
        TidyPreview preview = Preview(TidyOptions.None);

        Assert.Empty(preview.Rows);
        Assert.False(preview.HasChosen);
    }

    [Fact]
    public void Rows_DescribeTagChangesAndNumberedNames()
    {
        _player.AddFile("\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3", 10);
        TidyPreview preview = Preview(TidyOptions.Arrange | TidyOptions.CleanUp);

        TidyPreviewRow row = Row(preview, "Official Video");

        Assert.Equal("Title: Perfect · Artist: Ed Sheeran", row.TagChanges);
        Assert.Equal(TidyPreviewRow.NumberedNote, row.Note);
        Assert.Equal("\\MUSIC\\Ed Sheeran\\Singles\\Perfect (2).mp3", row.NewPath);
    }
}
