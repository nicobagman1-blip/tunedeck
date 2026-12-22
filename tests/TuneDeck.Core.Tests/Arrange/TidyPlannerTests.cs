using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Tests.Fakes;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Arrange;

/// <summary>The tidy-up planner against the fake player: layout, clean-up, clashes, depth, missing tags, emptied folders.</summary>
public sealed class TidyPlannerTests
{
    private readonly FakeStorage _player = new FakeStorage()
        .AddFile("\\capability_00.xml", Players.Nwz172fCapability)
        .AddFolder("\\MUSIC");

    private readonly Dictionary<string, SongTags> _tags = new(StringComparer.OrdinalIgnoreCase);

    private DeviceCapability Capability => new DeviceBrowser(_player).ReadCapability();

    private FolderNode Tree => new DeviceBrowser(_player).BuildTree("\\MUSIC")!;

    private TidyPlannerTests Song(string path, SongTags? tags = null, long size = 1000)
    {
        _player.AddFile(path, size);
        _tags[path] = tags ?? SongTags.Empty;
        return this;
    }

    private TidyPlan Plan(TidyOptions options = TidyOptions.Both)
    {
        FolderNode tree = Tree;
        IReadOnlyList<ScannedSong> scanned = TidyScan.Read(
            TidyPlanner.FilesIn(tree),
            path => _tags.TryGetValue(path, out SongTags? t) ? t : throw new TransferRefusedException(TagRules.Unreadable),
            null,
            CancellationToken.None);
        return TidyPlanner.Plan(Capability, tree, scanned, options);
    }

    private static SongChange Only(TidyPlan plan) => Assert.Single(plan.Changes);

    // --- Layout ---------------------------------------------------------------------------------

    [Fact]
    public void Arrange_PutsATaggedSongInArtistAlbumWithTrackNumber()
    {
        Song("\\MUSIC\\whatever.mp3", new SongTags("Perfect", "Ed Sheeran", "Divide", 5));

        SongChange change = Only(Plan(TidyOptions.Arrange));

        Assert.Equal("\\MUSIC\\Ed Sheeran\\Divide\\05 - Perfect.mp3", change.NewPath);
        Assert.False(change.ChangesTags);
        Assert.Null(change.Edit);
        Assert.True(change.Moves);
    }

    [Fact]
    public void Arrange_NoAlbum_GoesToSingles_AndNoTrackMeansNoNumber()
    {
        Song("\\MUSIC\\x.mp3", new SongTags("Perfect", "Ed Sheeran", string.Empty, null));

        Assert.Equal("\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3", Only(Plan(TidyOptions.Arrange)).NewPath);
    }

    [Fact]
    public void Arrange_UsesTheFolderSpellingAlreadyOnThePlayer()
    {
        _player.AddFile("\\MUSIC\\ed sheeran\\Singles\\Other.mp3", 10);
        _tags["\\MUSIC\\ed sheeran\\Singles\\Other.mp3"] = new SongTags("Other", "ed sheeran", string.Empty, null);
        Song("\\MUSIC\\x.mp3", new SongTags("Perfect", "Ed Sheeran", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Equal("\\MUSIC\\ed sheeran\\Singles\\Perfect.mp3", Only(plan).NewPath);
        Assert.Equal(1, plan.AlreadyTidy);
    }

    [Fact]
    public void Arrange_TwoSpellingsOfANewArtist_ShareOneFolder()
    {
        Song("\\MUSIC\\a.mp3", new SongTags("One", "The Band", string.Empty, null));
        Song("\\MUSIC\\b.mp3", new SongTags("Two", "THE BAND", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Equal(
            ["\\MUSIC\\The Band\\Singles\\One.mp3", "\\MUSIC\\The Band\\Singles\\Two.mp3"],
            plan.Changes.Select(c => c.NewPath));
    }

    [Fact]
    public void Arrange_AlreadyInPlace_IsCountedNotChanged()
    {
        Song("\\MUSIC\\Ed Sheeran\\Divide\\05 - Perfect.mp3", new SongTags("Perfect", "Ed Sheeran", "Divide", 5));

        TidyPlan plan = Plan();

        Assert.Empty(plan.Changes);
        Assert.Equal(1, plan.AlreadyTidy);
    }

    [Fact]
    public void Arrange_CaseOnlyDifference_IsARename()
    {
        Song("\\MUSIC\\Ed Sheeran\\Divide\\05 - perfect.mp3", new SongTags("Perfect", "Ed Sheeran", "Divide", 5));

        SongChange change = Only(Plan(TidyOptions.Arrange));

        Assert.Equal("\\MUSIC\\Ed Sheeran\\Divide\\05 - Perfect.mp3", change.NewPath);
        Assert.True(change.Renames);
        Assert.False(change.Moves);
        Assert.False(change.Numbered);
    }

    [Fact]
    public void Arrange_UnsafeCharactersInTags_AreMadeSafe()
    {
        Song("\\MUSIC\\x.mp3", new SongTags("What?", "AC/DC", "Live: 1992", 1));

        SongChange change = Only(Plan(TidyOptions.Arrange));

        Assert.Equal("\\MUSIC\\AC-DC\\Live - 1992\\01 - What.mp3", change.NewPath);
        Assert.True(TransferRules.CheckAdd(Capability, DevicePath.Name(change.NewPath), DevicePath.Parent(change.NewPath)) is null);
    }

    [Fact]
    public void Arrange_TraversalInTags_StaysInsideMusic()
    {
        Song("\\MUSIC\\x.mp3", new SongTags("..\\..\\evil", "..", "..\\..", null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Empty(plan.Changes);
        Assert.Equal(TidyPlanner.NoUsableName, Assert.Single(plan.Left).Reason);
    }

    [Fact]
    public void Arrange_LongTags_AreCapped()
    {
        Song("\\MUSIC\\x.mp3", new SongTags(new string('t', 240), new string('a', 240), new string('b', 240), 1));

        SongChange change = Only(Plan(TidyOptions.Arrange));

        IReadOnlyList<string> segments = DevicePath.Segments(change.NewPath);
        Assert.Equal(SongNames.MaxFolderNameLength, segments[1].Length);
        Assert.Equal(SongNames.MaxFolderNameLength, segments[2].Length);
        Assert.True(segments[3].Length <= SongNames.MaxFileNameLength);
    }

    // --- Missing tags ---------------------------------------------------------------------------

    [Fact]
    public void Arrange_WithoutCleanUp_SongsLackingArtistOrTitle_StayWithReason()
    {
        Song("\\MUSIC\\Ed Sheeran - Perfect.mp3", new SongTags("Perfect", string.Empty, string.Empty, null));
        Song("\\MUSIC\\Untitled.mp3", new SongTags(string.Empty, "Someone", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Empty(plan.Changes);
        Assert.Equal(
            [("\\MUSIC\\Ed Sheeran - Perfect.mp3", TidyPlanner.NoArtistTag), ("\\MUSIC\\Untitled.mp3", TidyPlanner.NoTitleTag)],
            plan.Left.Select(l => (l.Path, l.Reason)));
    }

    [Fact]
    public void Both_NameWithoutArtist_StaysWithReason()
    {
        Song("\\MUSIC\\Just A Title.mp3");

        TidyPlan plan = Plan();

        Assert.Equal(TidyPlanner.NoArtist, Assert.Single(plan.Left).Reason);
    }

    [Fact]
    public void UnreadableTagsAndOtherFiles_StayWithReason()
    {
        _player.AddFile("\\MUSIC\\Bad.mp3", 100);
        _player.AddFile("\\MUSIC\\cover.jpg", 100);
        Song("\\MUSIC\\Huge.mp3", SongTags.Empty, TagRules.MaxFileBytes + 1);

        TidyPlan plan = Plan();

        Assert.Equal(
            [("\\MUSIC\\Bad.mp3", TagRules.Unreadable), ("\\MUSIC\\cover.jpg", TidyScan.NotASong), ("\\MUSIC\\Huge.mp3", TagRules.TooLarge)],
            plan.Left.Select(l => (l.Path, l.Reason)));
    }

    // --- Clean-up -------------------------------------------------------------------------------

    [Fact]
    public void Both_FillsEmptyTagsFromTheName_ThenArranges()
    {
        Song("\\MUSIC\\Ed Sheeran - Perfect [Official Lyric Video].mp3");

        SongChange change = Only(Plan());

        Assert.Equal(new SongTags("Perfect", "Ed Sheeran", string.Empty, null), change.NewTags);
        Assert.Equal("\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3", change.NewPath);
        Assert.Equal(TagFields.Title | TagFields.Artist, change.Edit!.Fields);
    }

    [Fact]
    public void CleanUpOnly_RenamesInPlace_AndStripsNoiseFromTheTitleTag()
    {
        Song("\\MUSIC\\Autoheart - Baby Bird (Visualiser).mp3", new SongTags("Baby Bird (Visualiser)", string.Empty, "Album", null));

        SongChange change = Only(Plan(TidyOptions.CleanUp));

        Assert.Equal("\\MUSIC\\Autoheart - Baby Bird.mp3", change.NewPath);
        Assert.Equal(new SongTags("Baby Bird", "Autoheart", "Album", null), change.NewTags);
        Assert.Equal(TagFields.Title | TagFields.Artist, change.Edit!.Fields);
    }

    [Fact]
    public void CleanUpOnly_KeepsSetTagsAndNamesWithoutNoise()
    {
        Song("\\MUSIC\\Folder\\my song.mp3", new SongTags("Real Title", "Real Artist", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.CleanUp);

        Assert.Empty(plan.Changes);
        Assert.Equal(1, plan.AlreadyTidy);
    }

    [Fact]
    public void CleanUpOnly_FillsTheTrackNumberFromALeadingNumber()
    {
        Song("\\MUSIC\\03 - Song.mp3");

        SongChange change = Only(Plan(TidyOptions.CleanUp));

        Assert.Equal(new SongTags("Song", string.Empty, string.Empty, 3), change.NewTags);
        Assert.Equal("\\MUSIC\\03 - Song.mp3", change.NewPath);
        Assert.False(change.Renames);
    }

    // --- Clashes: never overwrite ---------------------------------------------------------------

    [Fact]
    public void NameTakenOnThePlayer_GetsANumber()
    {
        _player.AddFile("\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3", 10);
        _tags["\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3"] = new SongTags("Perfect", "Ed Sheeran", string.Empty, null);
        Song("\\MUSIC\\Ed Sheeran - Perfect.mp3");

        SongChange change = Only(Plan());

        Assert.Equal("\\MUSIC\\Ed Sheeran\\Singles\\Perfect (2).mp3", change.NewPath);
        Assert.True(change.Numbered);
    }

    [Fact]
    public void TwoSongsWantingOneName_SecondGetsANumber()
    {
        Song("\\MUSIC\\A\\Ed Sheeran - Perfect.mp3");
        Song("\\MUSIC\\B\\Ed Sheeran - Perfect (Official Video).mp3");

        TidyPlan plan = Plan();

        Assert.Equal(
            ["\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3", "\\MUSIC\\Ed Sheeran\\Singles\\Perfect (2).mp3"],
            plan.Changes.Select(c => c.NewPath));
        Assert.Equal([false, true], plan.Changes.Select(c => c.Numbered));
    }

    [Fact]
    public void ANameThatIsMovingAway_StillCountsAsTaken()
    {
        // b.mp3 wants a.mp3's name; a.mp3 moves away, but b must not depend on that happening first.
        Song("\\MUSIC\\Band\\Singles\\One.mp3", new SongTags("Two", "Band", string.Empty, null));
        Song("\\MUSIC\\x.mp3", new SongTags("One", "Band", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Equal(
            ["\\MUSIC\\Band\\Singles\\Two.mp3", "\\MUSIC\\Band\\Singles\\One (2).mp3"],
            plan.Changes.Select(c => c.NewPath));
    }

    [Fact]
    public void AFolderWithTheWantedFileName_CountsAsTaken()
    {
        _player.AddFolder("\\MUSIC\\Band\\Singles\\One.mp3");
        Song("\\MUSIC\\x.mp3", new SongTags("One", "Band", string.Empty, null));

        Assert.Equal("\\MUSIC\\Band\\Singles\\One (2).mp3", Only(Plan(TidyOptions.Arrange)).NewPath);
    }

    [Fact]
    public void AFileInTheWayOfAFolder_LeavesTheSong()
    {
        _player.AddFile("\\MUSIC\\Band", 10);
        Song("\\MUSIC\\x.mp3", new SongTags("One", "Band", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Contains(plan.Left, l => l.Path == "\\MUSIC\\x.mp3" && l.Reason == TidyPlanner.FileInTheWay);
    }

    [Fact]
    public void EveryNumberTaken_LeavesTheSong()
    {
        _player.AddFile("\\MUSIC\\Band\\Singles\\One.mp3", 10);
        for (int n = 2; n <= TidyPlanner.MaxNumber; n++)
        {
            _player.AddFile($"\\MUSIC\\Band\\Singles\\One ({n}).mp3", 10);
        }

        Song("\\MUSIC\\x.mp3", new SongTags("One", "Band", string.Empty, null));

        TidyPlan plan = Plan(TidyOptions.Arrange);

        Assert.Contains(plan.Left, l => l.Path == "\\MUSIC\\x.mp3" && l.Reason == TidyPlanner.NoFreeName);
    }

    // --- Depth ----------------------------------------------------------------------------------

    [Fact]
    public void PlayerAllowingTooFewLevels_LeavesSongsWithTheDepthReason()
    {
        Song("\\MUSIC\\x.mp3", new SongTags("One", "Band", "Album", 1));
        FolderNode tree = Tree;
        DeviceCapability shallow = Capability with { MaxDepth = 1 };
        IReadOnlyList<ScannedSong> scanned = TidyScan.Read(TidyPlanner.FilesIn(tree), p => _tags[p], null, CancellationToken.None);

        TidyPlan plan = TidyPlanner.Plan(shallow, tree, scanned, TidyOptions.Arrange);

        Assert.Empty(plan.Changes);
        Assert.Equal(TransferRules.CheckAdd(shallow, "01 - One.mp3", "\\MUSIC\\Band\\Album"), Assert.Single(plan.Left).Reason);
    }

    [Fact]
    public void ArrangedPaths_StayWithinTheSixLevelLimit()
    {
        Song("\\MUSIC\\1\\2\\3\\4\\5\\deep.mp3", new SongTags("One", "Band", "Album", 1));

        SongChange change = Only(Plan(TidyOptions.Arrange));

        Assert.Equal(2, TransferRules.Level(Capability, DevicePath.Parent(change.NewPath)));
    }

    // --- Emptied folders and the untick path ----------------------------------------------------

    [Fact]
    public void EmptiedFolders_AreListedDeepestFirst()
    {
        Song("\\MUSIC\\Old\\Sub\\Ed Sheeran - Perfect.mp3");
        Song("\\MUSIC\\Old\\Autoheart - Baby Bird.mp3");
        _player.AddFolder("\\MUSIC\\WasEmpty");

        TidyPlan plan = Plan();

        Assert.Equal(["\\MUSIC\\Old\\Sub", "\\MUSIC\\Old"], plan.EmptiedFolders(plan.Changes));
    }

    [Fact]
    public void EmptiedFolders_KeepFoldersWithOtherFilesOrIncomingSongs()
    {
        Song("\\MUSIC\\Old\\Ed Sheeran - Perfect.mp3");
        _player.AddFile("\\MUSIC\\Old\\cover.jpg", 10);
        Song("\\MUSIC\\Ed Sheeran\\Singles\\Ed Sheeran - Other.mp3");

        TidyPlan plan = Plan();

        Assert.Empty(plan.EmptiedFolders(plan.Changes));
    }

    [Fact]
    public void Untick_ASongKeepsItsFolder_AndOnlyChosenChangesCount()
    {
        Song("\\MUSIC\\Old\\Ed Sheeran - Perfect.mp3");
        Song("\\MUSIC\\Old\\Autoheart - Baby Bird.mp3");
        Song("\\MUSIC\\Other\\Band - Song.mp3");
        TidyPlan plan = Plan();

        IReadOnlyList<SongChange> chosen = plan.Changes.Where(c => !c.Path.Contains("Baby Bird", StringComparison.Ordinal)).ToList();

        Assert.Equal(["\\MUSIC\\Other"], plan.EmptiedFolders(chosen));
        Assert.Empty(plan.EmptiedFolders([]));
    }

    // --- Scan -----------------------------------------------------------------------------------

    [Fact]
    public void Scan_StopsOnCancel_AndOnDeviceFailure()
    {
        Song("\\MUSIC\\a.mp3");
        Song("\\MUSIC\\b.mp3");
        IReadOnlyList<FolderNode> files = TidyPlanner.FilesIn(Tree);
        using var cancel = new CancellationTokenSource();
        int reads = 0;

        Assert.Throws<OperationCanceledException>(() => TidyScan.Read(files, _ => { reads++; cancel.Cancel(); return SongTags.Empty; }, null, cancel.Token));
        Assert.Equal(1, reads);
        Assert.Throws<DeviceException>(() => TidyScan.Read(files, _ => throw new DeviceException("gone"), null, CancellationToken.None));
    }

    [Fact]
    public void Scan_ReportsProgressPerFile()
    {
        Song("\\MUSIC\\a.mp3");
        Song("\\MUSIC\\b.mp3");
        var seen = new List<int>();

        TidyScan.Read(TidyPlanner.FilesIn(Tree), _ => SongTags.Empty, new SyncProgress(seen.Add), CancellationToken.None);

        Assert.Equal([1, 2], seen);
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
