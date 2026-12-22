using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Tests.Fakes;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Transfers;

/// <summary>Applying a tidy-up (Q9): every kind of change, and unplugging at every step leaves each song playable or in the trash.</summary>
public sealed class PlayerOperationsTidyTests : IDisposable
{
    private const string Old = "\\MUSIC\\Ed Sheeran - Perfect (Official Video).mp3";
    private const string Moved = "\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3";
    private const string Secret = "SECRET-TITLE";

    private static readonly SongTags Empty = SongTags.Empty;
    private static readonly SongTags Filled = new("Perfect", "Ed Sheeran", string.Empty, null);

    private readonly Bench _bench = new();
    private readonly byte[] _original = FakeTagFiles.Song(Empty);

    public PlayerOperationsTidyTests() => Player.AddFile(Old, _original);

    public void Dispose() => _bench.Dispose();

    private FakeStorage Player => _bench.Player;

    private static SongChange Change(string newPath, SongTags oldTags, SongTags newTags, string from = Old) =>
        new(from, newPath, oldTags, newTags, Numbered: false);

    // --- Each kind of change --------------------------------------------------------------------

    [Fact]
    public void RenameOnly_IsDoneInPlace_WithoutCopying()
    {
        _bench.Ops.Tidy(Change("\\MUSIC\\Ed Sheeran - Perfect.mp3", Empty, Empty), null);

        Assert.Equal(_original, Player.Content("\\MUSIC\\Ed Sheeran - Perfect.mp3"));
        Assert.DoesNotContain(Old, Player.Files);
        Assert.Equal(["Rename " + Old], Player.Writes);
        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void MoveWithoutTagChange_CopiesVerifiesAndDeletes_WithoutTrash()
    {
        _bench.Ops.Tidy(Change(Moved, Filled, Filled), null);

        Assert.Equal(_original, Player.Content(Moved));
        Assert.DoesNotContain(Old, Player.Files);
        Assert.Empty(_bench.Trash.List());
        Assert.True(_bench.StagingIsEmpty);
    }

    [Fact]
    public void MoveWithNewTags_WritesTagsAtTheNewPlace_AndTrashesTheOld()
    {
        _bench.Ops.Tidy(Change(Moved, Empty, Filled), null);

        Assert.Equal(Filled, FakeTagFiles.TagsOf(Player.Content(Moved)));
        Assert.DoesNotContain(Old, Player.Files);
        Assert.Equal(Old, Assert.Single(_bench.Trash.List()).OriginalPath);
        Assert.True(_bench.StagingIsEmpty);
        Assert.Contains("\\MUSIC\\Ed Sheeran\\Singles", Player.Folders);
    }

    [Fact]
    public void SameNameWithNewTags_ReplacesTheSong_OldCopyInTrash()
    {
        _bench.Ops.Tidy(Change(Old, Empty, Filled), null);

        Assert.Equal(Filled, FakeTagFiles.TagsOf(Player.Content(Old)));
        Assert.Single(_bench.Trash.List());
        Assert.DoesNotContain(Player.Files, f => PartialFiles.IsPartial(DevicePath.Name(f)));
    }

    [Fact]
    public void CaseOnlyRenameWithNewTags_EndsWithTheNewCase()
    {
        string lower = Old.Replace("Perfect", "perfect", StringComparison.Ordinal);

        _bench.Ops.Tidy(Change(lower, Empty, Filled), null);

        Assert.Contains(lower, Player.Files);
        Assert.DoesNotContain(Old, Player.Files);
        Assert.Equal(Filled, FakeTagFiles.TagsOf(Player.Content(lower)));
    }

    [Fact]
    public void TagsAlreadyAsAsked_OnlyTheRenameIsLeft()
    {
        Player.AddFile("\\MUSIC\\b.mp3", FakeTagFiles.Song(Filled));

        _bench.Ops.Tidy(Change("\\MUSIC\\B2.mp3", Empty, Filled, from: "\\MUSIC\\b.mp3"), null);

        Assert.Contains("\\MUSIC\\B2.mp3", Player.Files);
        Assert.Empty(_bench.Trash.List());
        Assert.DoesNotContain(Player.Writes, w => w.StartsWith("Upload", StringComparison.Ordinal));
    }

    [Fact]
    public void KeepsOtherTagFields_ChangedAfterTheScan()
    {
        Player.AddFile("\\MUSIC\\c.mp3", FakeTagFiles.Song(new SongTags(string.Empty, string.Empty, "Album Set Later", 7)));

        _bench.Ops.Tidy(Change("\\MUSIC\\c.mp3", Empty, Filled, from: "\\MUSIC\\c.mp3"), null);

        Assert.Equal(new SongTags("Perfect", "Ed Sheeran", "Album Set Later", 7), FakeTagFiles.TagsOf(Player.Content("\\MUSIC\\c.mp3")));
    }

    // --- Never overwrite ------------------------------------------------------------------------

    [Fact]
    public void TargetTakenSincePlanning_IsRefused_AndNothingChanges()
    {
        Player.AddFile(Moved, 10);

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Tidy(Change(Moved, Empty, Filled), null));

        Assert.Equal(PlayerOperations.NameTaken, ex.Message);
        Assert.Equal(_original, Player.Content(Old));
        Assert.Equal(10, Player.Content(Moved).Length);
        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void SongGoneSincePlanning_IsRefused()
    {
        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Tidy(Change(Moved, Empty, Filled, from: "\\MUSIC\\gone.mp3"), null));

        Assert.Equal(PlayerOperations.NotOnPlayer, ex.Message);
    }

    [Fact]
    public void UnsafeTarget_IsRefusedBeforeAnything()
    {
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Tidy(Change("\\MUSIC\\A\\B\\C\\D\\E\\F\\G\\x.mp3", Empty, Filled), null));
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Tidy(Change("\\AudioBooks\\x.mp3", Empty, Filled), null));

        Assert.Empty(Player.Writes);
    }

    // --- Unplugged at every step: playable or in the trash (T4) ---------------------------------

    [Theory]
    [InlineData("CreateFolder")]
    [InlineData("Upload")]
    [InlineData("Rename")]
    [InlineData("DeleteFile")]
    [InlineData("read")]
    public void MoveWithTags_UnpluggedAtAnyStep_SongStaysPlayableOrInTrash(string step)
    {
        if (step == "read")
        {
            Player.UnplugMidRead = true;
        }
        else
        {
            Player.BeforeWrite = (op, _) => Player.Unplugged |= op == step;
        }

        Assert.Throws<DeviceException>(() => _bench.Ops.Tidy(Change(Moved, Empty, Filled), null));

        AssertSafeAfterReconnect(Moved);
    }

    [Theory]
    [InlineData("Upload")]
    [InlineData("DeleteFile")]
    [InlineData("Rename")]
    public void SameNameWithTags_UnpluggedAtAnyStep_SongStaysPlayableOrInTrash(string step)
    {
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == step;

        Assert.Throws<DeviceException>(() => _bench.Ops.Tidy(Change(Old, Empty, Filled), null));

        AssertSafeAfterReconnect(Old);
    }

    [Fact]
    public void MoveWithoutTags_UnpluggedAtTheDelete_LeavesBothCopies()
    {
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == "DeleteFile";

        Assert.Throws<DeviceException>(() => _bench.Ops.Tidy(Change(Moved, Filled, Filled), null));

        Player.Replug();
        Assert.Equal(_original, Player.Content(Old));
        Assert.Equal(_original, Player.Content(Moved));
    }

    // --- Logs (T6) ------------------------------------------------------------------------------

    [Fact]
    public void Tidy_LogsPathsButNoTagContents()
    {
        Player.AddFile("\\MUSIC\\track1.mp3", FakeTagFiles.Song(new SongTags(Secret + " (Official Video)", "Artist", string.Empty, null)));
        var change = Change("\\MUSIC\\track1.mp3", new SongTags(Secret + " (Official Video)", "Artist", string.Empty, null), new SongTags(Secret, "Artist", string.Empty, null), from: "\\MUSIC\\track1.mp3");

        _bench.Ops.Tidy(change, null);

        Assert.Contains(_bench.Log.Lines, l => l.Contains("\\MUSIC\\track1.mp3", StringComparison.Ordinal));
        Assert.DoesNotContain(_bench.Log.Lines, l => l.Contains(Secret, StringComparison.Ordinal));
    }

    // --- Empty folders --------------------------------------------------------------------------

    [Fact]
    public void RemoveEmptyFolder_RemovesItWithEmptySubfoldersAndLeftoverUploads()
    {
        Player.AddFolder("\\MUSIC\\Old\\Sub");
        Player.AddFile("\\MUSIC\\Old\\" + PartialFiles.TempName("x.mp3"), 5);

        _bench.Ops.RemoveEmptyFolder("\\MUSIC\\Old");

        Assert.DoesNotContain(Player.Folders, f => f.StartsWith("\\MUSIC\\Old", StringComparison.Ordinal));
    }

    [Fact]
    public void RemoveEmptyFolder_ThatHoldsAFile_IsRefusedAndKept()
    {
        Player.AddFile("\\MUSIC\\Old\\Sub\\song.mp3", 5);

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.RemoveEmptyFolder("\\MUSIC\\Old"));

        Assert.Equal(PlayerOperations.NotEmpty, ex.Message);
        Assert.Contains("\\MUSIC\\Old\\Sub\\song.mp3", Player.Files);
    }

    [Fact]
    public void RemoveEmptyFolder_RefusesTheMusicFolderItself()
    {
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.RemoveEmptyFolder("\\MUSIC"));
    }

    // --- Queue items ----------------------------------------------------------------------------

    [Fact]
    public void Planner_MakesOneItemPerSongThenFolders_AndRefusesUnsafeOnes()
    {
        DeviceSnapshot player = new DeviceBrowser(Player).Load();
        SongChange good = Change(Moved, Empty, Filled);
        SongChange tagsOnly = Change(Old, Empty, Filled);
        SongChange outside = Change("\\Record\\x.mp3", Empty, Filled);

        IReadOnlyList<TransferItem> items = TransferPlanner.Tidy(player, [good, tagsOnly, outside], ["\\MUSIC\\Old", "\\MUSIC"]);

        Assert.Equal(
            [
                $"Tidy {Old} to {Moved} with new tags",
                $"Change tags of {Old}",
                $"Tidy {Old} to \\Record\\x.mp3 with new tags",
                "Remove empty folder \\MUSIC\\Old",
                "Remove empty folder \\MUSIC",
            ],
            items.Select(i => i.Title));
        Assert.Equal(
            [TransferState.Waiting, TransferState.Waiting, TransferState.Refused, TransferState.Waiting, TransferState.Refused],
            items.Select(i => i.State));
    }

    // Reconnect, remove leftovers as on connect, then the song must be complete somewhere or in the trash.
    private void AssertSafeAfterReconnect(string newPath)
    {
        Player.Replug();
        PartialFiles.RemoveLeftovers(Player, _bench.Log);
        byte[] edited = FakeTagFiles.Song(Filled);
        bool playable = new[] { Old, newPath }.Any(p => Player.Files.Contains(p) && (Player.Content(p).SequenceEqual(_original) || Player.Content(p).SequenceEqual(edited)));
        bool inTrash = _bench.Trash.List().Any(e => e.OriginalPath == Old && File.ReadAllBytes(e.LocalFile).SequenceEqual(_original));
        Assert.True(playable || inTrash, string.Join(", ", Player.Files));
        Assert.DoesNotContain(Player.Files, f => PartialFiles.IsPartial(DevicePath.Name(f)));
        Assert.True(_bench.StagingIsEmpty);
    }
}
