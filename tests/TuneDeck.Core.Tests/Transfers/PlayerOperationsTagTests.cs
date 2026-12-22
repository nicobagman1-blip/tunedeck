using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.Core.Tests.Transfers;

/// <summary>Reading tags, the on-device round trip (Q8, ADR 0007) at every failure step, and adding with tags.</summary>
public sealed class PlayerOperationsTagTests : IDisposable
{
    private const string Song = "\\MUSIC\\Beta\\Album\\01 - One.mp3";
    private const string Secret = "SECRET-TAG-TEXT";

    private static readonly SongTags Old = new("One", "Beta", "Album", 1);
    private static readonly SongTags New = new("Uno " + Secret, "Beta Band", "Album", 1);

    private readonly Bench _bench = new();
    private readonly byte[] _original = FakeTagFiles.Song(Old);

    public PlayerOperationsTagTests() => Player.AddFile(Song, _original);

    public void Dispose() => _bench.Dispose();

    private FakeStorage Player => _bench.Player;

    private static TagEdit All(SongTags tags) => new(TagFields.All, tags);

    // --- Read ----------------------------------------------------------------------------------------

    [Fact]
    public void ReadTags_ReturnsTheSongsTags_WithoutWriting()
    {
        SongTags read = _bench.Ops.ReadTags(Song);

        Assert.Equal(Old, read);
        Assert.Equal(0, Player.WriteScopesOpened);
        Assert.True(_bench.StagingIsEmpty);
    }

    [Fact]
    public void ReadTags_CleansAndCapsWhatItReads()
    {
        Player.AddFile("\\MUSIC\\Long.mp3", FakeTagFiles.Song(new SongTags(new string('x', 5000), " A\t\tB ", string.Empty, 4000)));

        SongTags read = _bench.Ops.ReadTags("\\MUSIC\\Long.mp3");

        Assert.Equal(TagRules.MaxTextLength, read.Title.Length);
        Assert.Equal("A B", read.Artist);
        Assert.Null(read.TrackNumber);
    }

    [Fact]
    public void ReadTags_MalformedTags_RefusedAndLoggedWithoutContents()
    {
        Player.AddFile("\\MUSIC\\Bad.mp3", FakeTagFiles.Malformed());

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.ReadTags("\\MUSIC\\Bad.mp3"));

        Assert.Equal(TagRules.Unreadable, ex.Message);
        Assert.Contains(_bench.Log.Lines, l => l.Contains("Bad.mp3", StringComparison.Ordinal));
        Assert.True(_bench.StagingIsEmpty);
    }

    [Theory]
    [InlineData("\\Record\\FM\\FM001.mp3")]
    [InlineData("\\AudioBooks\\Book.m4b")]
    [InlineData("\\capability_00.xml")]
    public void ReadTags_OutsideMusicAndAudiobooksOrNotASong_Refused(string path)
    {
        Player.AddFile("\\AudioBooks\\Book.m4b", FakeTagFiles.Song(Old));

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.ReadTags(path));

        Assert.Empty(_bench.Tags.Reads);
    }

    // --- Audiobooks (Q17 said step 6, Q20) -------------------------------------------------------------

    [Fact]
    public void ReadTags_Audiobook_ReturnsItsTags()
    {
        Player.AddFile("\\AudioBooks\\Book\\01.mp3", FakeTagFiles.Song(Old));

        Assert.Equal(Old, _bench.Ops.ReadTags("\\AudioBooks\\Book\\01.mp3"));
    }

    [Fact]
    public void EditTags_Audiobook_ReplacesItAndKeepsTheOldCopyInTheTrash()
    {
        const string Book = "\\AudioBooks\\Book\\01.mp3";
        Player.AddFile(Book, FakeTagFiles.Song(Old));

        Assert.True(_bench.Ops.EditTags(Book, All(New), null));

        Assert.Equal(New, FakeTagFiles.TagsOf(Player.Content(Book)));
        Assert.Equal(Book, Assert.Single(_bench.Trash.List()).OriginalPath);
    }

    [Fact]
    public void ReadTags_TooLargeFile_RefusedBeforeDownloading()
    {
        Player.RawEntries.Add(("\\MUSIC", new DeviceEntry("Huge.mp3", IsFolder: false, TagRules.MaxFileBytes + 1)));

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.ReadTags("\\MUSIC\\Huge.mp3"));

        Assert.Equal(TagRules.TooLarge, ex.Message);
        Assert.Empty(_bench.Tags.Reads);
    }

    [Fact]
    public void ReadTags_SongGone_Refused()
    {
        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.ReadTags("\\MUSIC\\Gone.mp3"));

        Assert.Equal(PlayerOperations.NotOnPlayer, ex.Message);
    }

    // --- Edit on the player: success ------------------------------------------------------------------

    [Fact]
    public void EditTags_UploadsNewCopy_TrashesOld_ThenRenames()
    {
        bool changed = _bench.Ops.EditTags(Song, All(New), null);

        Assert.True(changed);
        Assert.Equal(New, FakeTagFiles.TagsOf(Player.Content(Song)));
        Assert.Equal(
            [$"Upload \\MUSIC\\Beta\\Album\\~tdpart~01 - One.mp3", $"DeleteFile {Song}", $"Rename \\MUSIC\\Beta\\Album\\~tdpart~01 - One.mp3"],
            Player.Writes);
        var trashed = Assert.Single(_bench.Trash.List());
        Assert.Equal(Song, trashed.OriginalPath);
        Assert.Equal(_original, File.ReadAllBytes(trashed.LocalFile));
        Assert.False(Player.WritesAllowed);
        Assert.True(_bench.StagingIsEmpty);
    }

    [Fact]
    public void EditTags_FolderEdit_KeepsEachSongsTitleAndTrack()
    {
        var edit = new TagEdit(TagFields.Artist | TagFields.Album, new SongTags("ignored", "New Artist", "New Album", 99));

        _bench.Ops.EditTags(Song, edit, null);

        Assert.Equal(new SongTags("One", "New Artist", "New Album", 1), FakeTagFiles.TagsOf(Player.Content(Song)));
    }

    [Fact]
    public void EditTags_SameTags_ChangesNothing()
    {
        bool changed = _bench.Ops.EditTags(Song, All(Old), null);

        Assert.False(changed);
        Assert.Empty(Player.Writes);
        Assert.Equal(_original, Player.Content(Song));
        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void EditTags_ReportsProgressUpToTheEnd()
    {
        List<double> reports = [];

        _bench.Ops.EditTags(Song, All(New), new SyncProgress(reports.Add));

        Assert.NotEmpty(reports);
        Assert.Equal(reports.Order(), reports);
        Assert.InRange(reports[^1], 0.9, 1.0);
    }

    [Fact]
    public void EditTags_LogsPathsButNoTagContents()
    {
        _bench.Ops.EditTags(Song, All(New), null);

        Assert.Contains(_bench.Log.Lines, l => l.Contains(Song, StringComparison.Ordinal));
        Assert.DoesNotContain(_bench.Log.Lines, l => l.Contains(Secret, StringComparison.Ordinal) || l.Contains("Beta Band", StringComparison.Ordinal));
    }

    // --- Edit on the player: refusals change nothing --------------------------------------------------

    [Fact]
    public void EditTags_TagWriteFails_RefusedBeforeAnyDeviceWrite()
    {
        _bench.Tags.FailWrites = true;

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Assert.Equal(TagRules.Unreadable, ex.Message);
        AssertUntouched();
    }

    [Fact]
    public void EditTags_MalformedTags_RefusedBeforeAnyDeviceWrite()
    {
        Player.AddFile(Song, FakeTagFiles.Malformed());

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Assert.Empty(Player.Writes);
        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void EditTags_NotEnoughSpace_RefusedBeforeAnyDeviceWrite()
    {
        Player.Space = new StorageSpace(2_000_000_000, 100);

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Assert.Equal(PlayerOperations.NoSpace, ex.Message);
        AssertUntouched();
    }

    [Fact]
    public void EditTags_NotEditable_RefusedWithoutOpeningWrites()
    {
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.EditTags("\\Record\\FM\\FM001.mp3", All(New), null));

        Assert.Equal(0, Player.WriteScopesOpened);
    }

    // --- Edit on the player: a failure at each step leaves the song playable or in the trash ------

    [Fact]
    public void EditTags_UnplugWhileDownloading_KeepsTheOriginal()
    {
        Player.UnplugMidRead = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Replug();
        AssertUntouched();
    }

    [Fact]
    public void EditTags_UnplugMidUpload_KeepsTheOriginal_AndTheHalfCopyGoesOnReconnect()
    {
        Player.UnplugMidUpload = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Replug();
        AssertUntouched();
    }

    [Fact]
    public void EditTags_UploadSizeWrong_RemovesTheCopy_KeepsTheOriginal()
    {
        Player.UploadsShort = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.EditTags(Song, All(New), null));

        AssertUntouched();
        Assert.DoesNotContain(Player.Files, f => PartialFiles.IsPartial(f.Split('\\')[^1]));
    }

    [Fact]
    public void EditTags_UnplugWhileCopyingToTrash_KeepsTheOriginal()
    {
        Player.BeforeWrite = (op, _) => Player.UnplugMidRead |= op == "Upload";

        Assert.Throws<DeviceException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Replug();
        AssertUntouched();
    }

    [Fact]
    public void EditTags_UnplugAtTheDelete_KeepsTheOriginal_AndATrashCopy()
    {
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == "DeleteFile";

        Assert.Throws<DeviceException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Replug();
        Assert.Equal(_original, Player.Content(Song));
        Assert.Equal(_original, File.ReadAllBytes(Assert.Single(_bench.Trash.List()).LocalFile));
    }

    [Fact]
    public void EditTags_UnplugAtTheRename_LeavesTheOriginalInTheTrash()
    {
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == "Rename";

        Assert.Throws<DeviceException>(() => _bench.Ops.EditTags(Song, All(New), null));

        Replug();
        Assert.DoesNotContain(Song, Player.Files);
        var trashed = Assert.Single(_bench.Trash.List());
        Assert.Equal(Song, trashed.OriginalPath);
        Assert.Equal(_original, File.ReadAllBytes(trashed.LocalFile));
    }

    // --- Add with tags --------------------------------------------------------------------------------

    [Fact]
    public void AddFileWithTags_UploadsATaggedCopy_AndNeverChangesThePcFile()
    {
        string pcFile = Path.Combine(_bench.Root, "pc", "New.mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(pcFile)!);
        byte[] pcContent = FakeTagFiles.Song(Old);
        File.WriteAllBytes(pcFile, pcContent);
        File.SetAttributes(pcFile, FileAttributes.ReadOnly);
        DateTime written = File.GetLastWriteTimeUtc(pcFile);

        _bench.Ops.AddFileWithTags(pcFile, "\\MUSIC\\Beta", All(New), null);

        Assert.Equal(New, FakeTagFiles.TagsOf(Player.Content("\\MUSIC\\Beta\\New.mp3")));
        Assert.Equal(pcContent, File.ReadAllBytes(pcFile));
        Assert.Equal(written, File.GetLastWriteTimeUtc(pcFile));
        Assert.All(_bench.Tags.Written, path => Assert.StartsWith(Path.GetFullPath(_bench.Staging), path, StringComparison.OrdinalIgnoreCase));
        Assert.True(_bench.StagingIsEmpty);
        File.SetAttributes(pcFile, FileAttributes.Normal);
    }

    [Fact]
    public void AddFileWithTags_TagWriteFails_RefusedAndNothingUploaded()
    {
        string pcFile = _bench.PcFile("New.mp3");
        _bench.Tags.FailWrites = true;

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFileWithTags(pcFile, "\\MUSIC", All(New), null));

        Assert.Empty(Player.Writes);
        Assert.True(_bench.StagingIsEmpty);
    }

    [Fact]
    public void AddFileWithTags_PcFileGone_Refused()
    {
        var ex = Assert.Throws<TransferRefusedException>(
            () => _bench.Ops.AddFileWithTags(Path.Combine(_bench.Root, "gone.mp3"), "\\MUSIC", All(New), null));

        Assert.Equal(PlayerOperations.LocalUnreadable, ex.Message);
    }

    private void Replug()
    {
        Player.Replug();
        PartialFiles.RemoveLeftovers(Player, _bench.Log);
    }

    // The song is on the player exactly as before, nothing is in the trash, no copy is left over.
    private void AssertUntouched()
    {
        Assert.Equal(_original, Player.Content(Song));
        Assert.Empty(_bench.Trash.List());
        Assert.DoesNotContain(Player.Files, f => f.Contains(PartialFiles.Prefix, StringComparison.Ordinal));
        Assert.True(_bench.StagingIsEmpty);
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
