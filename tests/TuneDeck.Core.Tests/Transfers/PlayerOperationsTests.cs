using TuneDeck.Core.Devices;
using TuneDeck.Core.Tests.Fakes;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Transfers;

public sealed class PlayerOperationsTests : IDisposable
{
    private readonly Bench _bench = new();

    public void Dispose() => _bench.Dispose();

    private FakeStorage Player => _bench.Player;

    // --- Add ---------------------------------------------------------------------------------

    [Fact]
    public void AddFile_UploadsUnderTemporaryName_ThenRenames()
    {
        string song = _bench.PcFile("New.mp3");

        _bench.Ops.AddFile(song, "\\MUSIC\\Beta", null);

        Assert.Equal(File.ReadAllBytes(song), Player.Content("\\MUSIC\\Beta\\New.mp3"));
        Assert.Equal(
            ["Upload \\MUSIC\\Beta\\~tdpart~New.mp3", "Rename \\MUSIC\\Beta\\~tdpart~New.mp3"],
            Player.Writes);
        Assert.False(Player.WritesAllowed);
    }

    [Fact]
    public void AddFile_ReportsProgressUpToOne()
    {
        string song = _bench.PcFile("New.mp3", 300_000);
        List<double> reports = [];

        _bench.Ops.AddFile(song, "\\MUSIC", new SyncProgress(reports.Add));

        Assert.NotEmpty(reports);
        Assert.Equal(1.0, reports[^1]);
        Assert.Equal(reports.OrderBy(r => r), reports);
    }

    [Fact]
    public void AddFile_UnplayableFormat_RefusedBeforeAnyWrite()
    {
        string flac = _bench.PcFile("Lossless.flac");

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFile(flac, "\\MUSIC", null));

        Assert.Contains(".flac", ex.Message, StringComparison.Ordinal);
        Assert.Empty(Player.Writes);
        Assert.Equal(0, Player.WriteScopesOpened);
    }

    [Fact]
    public void AddFile_TooDeep_RefusedBeforeAnyWrite()
    {
        string song = _bench.PcFile("Deep.mp3");

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFile(song, "\\MUSIC\\1\\2\\3\\4\\5\\6\\7", null));

        Assert.Empty(Player.Writes);
    }

    [Fact]
    public void AddFile_AtDepthLimit_CreatesMissingFolders()
    {
        string song = _bench.PcFile("Deep.mp3");

        _bench.Ops.AddFile(song, "\\MUSIC\\1\\2\\3\\4\\5\\6", null);

        Assert.Contains("\\MUSIC\\1\\2\\3\\4\\5\\6\\Deep.mp3", Player.Files);
    }

    [Fact]
    public void AddFile_UsesThePlayersSpellingOfTheContentFolder()
    {
        var player = new FakeStorage().AddFile("\\capability_00.xml", Players.Nwz172fCapability).AddFolder("\\Music");
        using var bench = new Bench(player);
        string song = bench.PcFile("New.mp3");

        bench.Ops.AddFile(song, "\\MUSIC\\Band", null);

        Assert.Contains("\\Music\\Band\\New.mp3", player.Files);
    }

    [Fact]
    public void AddFile_NameTaken_RefusedWithoutOverwriting()
    {
        string song = _bench.PcFile("loose.MP3");

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFile(song, "\\MUSIC", null));

        Assert.Equal(500, Player.Content("\\MUSIC\\Loose.mp3").Length);
        Assert.Empty(Player.Writes);
    }

    [Fact]
    public void AddFile_NotEnoughSpace_Refused()
    {
        Player.Space = new StorageSpace(2_000_000_000, 100);
        string song = _bench.PcFile("Big.mp3", 5000);

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFile(song, "\\MUSIC", null));

        Assert.Equal(PlayerOperations.NoSpace, ex.Message);
        Assert.Empty(Player.Writes);
    }

    [Fact]
    public void AddFile_MissingPcFile_Refused() =>
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFile(Path.Combine(_bench.Root, "gone.mp3"), "\\MUSIC", null));

    [Fact]
    public void AddFile_ToRecordings_Refused()
    {
        string song = _bench.PcFile("New.mp3");

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.AddFile(song, "\\Record\\FM", null));

        Assert.Equal(TransferRules.AddOnlyToMusic, ex.Message);
    }

    [Fact]
    public void AddFile_UnplugMidUpload_ThrowsAndLeavesOnlyAPartialFile()
    {
        string song = _bench.PcFile("New.mp3");
        Player.UnplugMidUpload = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.AddFile(song, "\\MUSIC", null));

        Assert.DoesNotContain("\\MUSIC\\New.mp3", Player.Files);
        Assert.Contains("\\MUSIC\\~tdpart~New.mp3", Player.Files);
        Assert.False(Player.WritesAllowed);
    }

    [Fact]
    public void AddFile_SizeMismatchAfterUpload_RemovesTheTemporaryFile()
    {
        string song = _bench.PcFile("New.mp3");
        Player.UploadsShort = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.AddFile(song, "\\MUSIC", null));

        Assert.DoesNotContain(Player.Files, f => f.Contains("New.mp3", StringComparison.Ordinal));
    }

    [Fact]
    public void AddFile_LeftoverTemporaryFile_IsReplaced()
    {
        Player.AddFile("\\MUSIC\\~tdpart~New.mp3", 10);
        string song = _bench.PcFile("New.mp3");

        _bench.Ops.AddFile(song, "\\MUSIC", null);

        Assert.Equal(4000, Player.Content("\\MUSIC\\New.mp3").Length);
        Assert.DoesNotContain("\\MUSIC\\~tdpart~New.mp3", Player.Files);
    }

    // --- Delete ------------------------------------------------------------------------------

    [Fact]
    public void Delete_File_GoesToTrashThenOffThePlayer()
    {
        byte[] original = Player.Content("\\MUSIC\\Loose.mp3");

        _bench.Ops.Delete("\\MUSIC\\Loose.mp3", null, CancellationToken.None);

        Assert.DoesNotContain("\\MUSIC\\Loose.mp3", Player.Files);
        var entry = Assert.Single(_bench.Trash.List());
        Assert.Equal("\\MUSIC\\Loose.mp3", entry.OriginalPath);
        Assert.Equal(original, File.ReadAllBytes(entry.LocalFile));
    }

    [Fact]
    public void Delete_Folder_TrashesEveryFileAndRemovesFolders()
    {
        _bench.Ops.Delete("\\MUSIC\\Beta", null, CancellationToken.None);

        Assert.DoesNotContain(Player.Folders, f => f.StartsWith("\\MUSIC\\Beta", StringComparison.Ordinal));
        Assert.Equal(
            ["\\MUSIC\\Beta\\Album\\01 - One.mp3", "\\MUSIC\\Beta\\Album\\02 - Two.mp3"],
            _bench.Trash.List().Select(e => e.OriginalPath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Delete_UnplugWhileCopyingToTrash_LeavesThePlayerFileAndNoTrashEntry()
    {
        Player.UnplugMidRead = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.Delete("\\MUSIC\\Loose.mp3", null, CancellationToken.None));

        Assert.Contains("\\MUSIC\\Loose.mp3", Player.Files);
        Assert.Empty(_bench.Trash.List());
        Assert.DoesNotContain("DeleteFile \\MUSIC\\Loose.mp3", Player.Writes);
    }

    [Fact]
    public void Delete_UnplugAtTheDelete_KeepsTheTrashCopy()
    {
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == "DeleteFile";

        Assert.Throws<DeviceException>(() => _bench.Ops.Delete("\\MUSIC\\Loose.mp3", null, CancellationToken.None));

        Player.Unplugged = false;
        Assert.Contains("\\MUSIC\\Loose.mp3", Player.Files);
        Assert.Single(_bench.Trash.List());
    }

    [Fact]
    public void Delete_UnplugMidFolder_KeepsEveryFileSomewhere()
    {
        int deletes = 0;
        Player.BeforeWrite = (op, _) => Player.Unplugged |= op == "DeleteFile" && ++deletes == 2;

        Assert.Throws<DeviceException>(() => _bench.Ops.Delete("\\MUSIC\\Beta", null, CancellationToken.None));

        Player.Unplugged = false;
        string[] songs = ["\\MUSIC\\Beta\\Album\\01 - One.mp3", "\\MUSIC\\Beta\\Album\\02 - Two.mp3"];
        string[] trashed = _bench.Trash.List().Select(e => e.OriginalPath).ToArray();
        Assert.All(songs, song => Assert.True(Player.Files.Contains(song) || trashed.Contains(song)));
    }

    [Fact]
    public void Delete_FolderWithUnsafeEntry_RefusedBeforeAnyWrite()
    {
        Player.RawEntries.Add(("\\MUSIC\\alpha", new DeviceEntry("..", IsFolder: false, 10)));

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Delete("\\MUSIC\\alpha", null, CancellationToken.None));

        Assert.Equal(PlayerOperations.UnsafeContents, ex.Message);
        Assert.Empty(Player.Writes);
    }

    [Fact]
    public void Delete_RemovesPartialUploadsInsideTheFolderDirectly()
    {
        Player.AddFile("\\MUSIC\\alpha\\~tdpart~Half.mp3", 10);

        _bench.Ops.Delete("\\MUSIC\\alpha", null, CancellationToken.None);

        Assert.DoesNotContain(Player.Files, f => f.StartsWith("\\MUSIC\\alpha", StringComparison.Ordinal));
        Assert.Equal(["\\MUSIC\\alpha\\Song.wma"], _bench.Trash.List().Select(e => e.OriginalPath));
    }

    [Theory]
    [InlineData("\\MUSIC")]
    [InlineData("\\Setup.exe")]
    [InlineData("\\capability_00.xml")]
    [InlineData("\\DevIcon.fil")]
    public void ProtectedAndSystemPaths_RefusedEverywhere(string path)
    {
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Delete(path, null, CancellationToken.None));
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Rename(path, "x.exe"));
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Move(path, "\\MUSIC\\alpha", null, CancellationToken.None));
        Assert.Empty(Player.Writes);
    }

    [Fact]
    public void Delete_Gone_Refused() =>
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Delete("\\MUSIC\\Nope.mp3", null, CancellationToken.None));

    // --- Rename ------------------------------------------------------------------------------

    [Fact]
    public void Rename_File()
    {
        _bench.Ops.Rename("\\MUSIC\\Loose.mp3", "Tight.mp3");

        Assert.Contains("\\MUSIC\\Tight.mp3", Player.Files);
        Assert.DoesNotContain("\\MUSIC\\Loose.mp3", Player.Files);
    }

    [Fact]
    public void Rename_Folder_KeepsItsContents()
    {
        _bench.Ops.Rename("\\MUSIC\\Beta", "Gamma");

        Assert.Contains("\\MUSIC\\Gamma\\Album\\01 - One.mp3", Player.Files);
    }

    [Fact]
    public void Rename_CaseOnly_IsAllowed()
    {
        _bench.Ops.Rename("\\MUSIC\\Loose.mp3", "LOOSE.mp3");

        Assert.Contains("\\MUSIC\\LOOSE.mp3", Player.Files);
    }

    [Fact]
    public void Rename_ToTakenName_Refused()
    {
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Rename("\\MUSIC\\Beta", "ALPHA"));
        Assert.Empty(Player.Writes);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a\\b.mp3")]
    [InlineData("what?.mp3")]
    [InlineData("Loose.flac")]
    [InlineData("~tdpart~Loose.mp3")]
    public void Rename_InvalidName_Refused(string newName)
    {
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Rename("\\MUSIC\\Loose.mp3", newName));
        Assert.Empty(Player.Writes);
    }

    // --- Move --------------------------------------------------------------------------------

    [Fact]
    public void Move_File_CopiesVerifiesThenDeletesTheOriginal()
    {
        byte[] original = Player.Content("\\MUSIC\\Loose.mp3");

        _bench.Ops.Move("\\MUSIC\\Loose.mp3", "\\MUSIC\\alpha", null, CancellationToken.None);

        Assert.Equal(original, Player.Content("\\MUSIC\\alpha\\Loose.mp3"));
        Assert.DoesNotContain("\\MUSIC\\Loose.mp3", Player.Files);
        Assert.Equal("DeleteFile \\MUSIC\\Loose.mp3", Player.Writes[^1]);
        Assert.False(Directory.Exists(_bench.Staging) && Directory.EnumerateFileSystemEntries(_bench.Staging).Any());
    }

    [Fact]
    public void Move_Folder_RebuildsItAtTheTarget()
    {
        _bench.Ops.Move("\\MUSIC\\Beta", "\\MUSIC\\alpha", null, CancellationToken.None);

        Assert.Contains("\\MUSIC\\alpha\\Beta\\Album\\01 - One.mp3", Player.Files);
        Assert.Contains("\\MUSIC\\alpha\\Beta\\Album\\02 - Two.mp3", Player.Files);
        Assert.DoesNotContain(Player.Folders, f => f.StartsWith("\\MUSIC\\Beta", StringComparison.Ordinal));
    }

    [Fact]
    public void Move_UnplugMidUpload_KeepsTheOriginal()
    {
        Player.UnplugMidUpload = true;

        Assert.Throws<DeviceException>(() => _bench.Ops.Move("\\MUSIC\\Loose.mp3", "\\MUSIC\\alpha", null, CancellationToken.None));

        Assert.Contains("\\MUSIC\\Loose.mp3", Player.Files);
        Assert.DoesNotContain("\\MUSIC\\alpha\\Loose.mp3", Player.Files);
    }

    [Fact]
    public void Move_ToAnotherTab_Refused() =>
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Move("\\MUSIC\\Loose.mp3", "\\AudioBooks", null, CancellationToken.None));

    [Fact]
    public void Move_FolderIntoItself_Refused() =>
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Move("\\MUSIC\\Beta", "\\MUSIC\\Beta\\Album", null, CancellationToken.None));

    [Fact]
    public void Move_FolderPastDepthLimit_Refused()
    {
        Player.AddFolder("\\MUSIC\\1\\2\\3\\4\\5");

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Move("\\MUSIC\\Beta", "\\MUSIC\\1\\2\\3\\4\\5", null, CancellationToken.None));
        Assert.Empty(Player.Writes);
    }

    // --- Restore and new folder --------------------------------------------------------------

    [Fact]
    public void Restore_PutsTheFileBack_AndEmptiesTheEntry()
    {
        byte[] original = Player.Content("\\MUSIC\\Beta\\Album\\01 - One.mp3");
        _bench.Ops.Delete("\\MUSIC\\Beta", null, CancellationToken.None);
        var entry = _bench.Trash.List().Single(e => e.Name == "01 - One.mp3");

        _bench.Ops.Restore(entry, null);

        Assert.Equal(original, Player.Content("\\MUSIC\\Beta\\Album\\01 - One.mp3"));
        Assert.DoesNotContain(_bench.Trash.List(), e => e.Id == entry.Id);
    }

    [Fact]
    public void Restore_WhenTheNameIsTakenAgain_RefusedAndKept()
    {
        _bench.Ops.Delete("\\MUSIC\\Loose.mp3", null, CancellationToken.None);
        Player.AddFile("\\MUSIC\\Loose.mp3", 7);
        var entry = Assert.Single(_bench.Trash.List());

        Assert.Throws<TransferRefusedException>(() => _bench.Ops.Restore(entry, null));

        Assert.Single(_bench.Trash.List());
        Assert.Equal(7, Player.Content("\\MUSIC\\Loose.mp3").Length);
    }

    [Fact]
    public void Restore_DamagedCopy_Refused()
    {
        _bench.Ops.Delete("\\MUSIC\\Loose.mp3", null, CancellationToken.None);
        var entry = Assert.Single(_bench.Trash.List());
        File.WriteAllBytes(entry.LocalFile, [1, 2, 3]);

        var ex = Assert.Throws<TransferRefusedException>(() => _bench.Ops.Restore(entry, null));

        Assert.Equal(PlayerOperations.TrashDamaged, ex.Message);
    }

    [Fact]
    public void CreateFolder_AndRefuseItTwice()
    {
        _bench.Ops.CreateFolder("\\MUSIC", "New");

        Assert.Contains("\\MUSIC\\New", Player.Folders);
        Assert.Throws<TransferRefusedException>(() => _bench.Ops.CreateFolder("\\MUSIC", "new"));
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
