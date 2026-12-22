using TuneDeck.Core.Devices;
using TuneDeck.Core.Tests.Fakes;

namespace TuneDeck.Core.Tests.Trash;

public sealed class TrashStoreTests : IDisposable
{
    private readonly Bench _bench = new();

    public void Dispose() => _bench.Dispose();

    private Core.Trash.TrashEntry TrashLoose()
    {
        using (_bench.Player.AllowWrites())
        {
            return _bench.Trash.MoveToTrash(_bench.Player, "\\MUSIC\\Loose.mp3", 500);
        }
    }

    [Fact]
    public void MoveToTrash_StoresTheCopyUnderTheDayFolder()
    {
        var entry = TrashLoose();

        Assert.Equal(Path.Combine(_bench.Trash.Root, "2026-12-22", entry.Id, "Loose.mp3"), entry.LocalFile);
        Assert.Equal(500, new FileInfo(entry.LocalFile).Length);
        Assert.Equal("WALKMAN NWZ-B172F", entry.DeviceName);
        Assert.DoesNotContain("\\MUSIC\\Loose.mp3", _bench.Player.Files);
    }

    [Fact]
    public void MoveToTrash_SizeDiffersFromWhatThePlayerReported_KeepsThePlayerFile()
    {
        using (_bench.Player.AllowWrites())
        {
            Assert.Throws<DeviceException>(() => _bench.Trash.MoveToTrash(_bench.Player, "\\MUSIC\\Loose.mp3", 501));
        }

        Assert.Contains("\\MUSIC\\Loose.mp3", _bench.Player.Files);
        Assert.Empty(_bench.Trash.List());
        Assert.Empty(Directory.EnumerateFiles(_bench.Trash.Root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void MoveToTrash_RefusesUnsafePath()
    {
        using (_bench.Player.AllowWrites())
        {
            Assert.Throws<ArgumentException>(() => _bench.Trash.MoveToTrash(_bench.Player, "\\MUSIC\\..\\x", 1));
        }
    }

    [Fact]
    public void MoveToTrash_NameWithWindowsInvalidCharacters_IsSanitisedLocally()
    {
        _bench.Player.AddFile("\\MUSIC\\What? Now.mp3", 30);
        using (_bench.Player.AllowWrites())
        {
            var entry = _bench.Trash.MoveToTrash(_bench.Player, "\\MUSIC\\What? Now.mp3", 30);

            Assert.Equal("What_ Now.mp3", Path.GetFileName(entry.LocalFile));
            Assert.Equal("What? Now.mp3", entry.Name);
        }
    }

    [Fact]
    public void List_RoundTripsTheEntry()
    {
        var entry = TrashLoose();

        var listed = Assert.Single(_bench.Trash.List());

        Assert.Equal(entry, listed);
    }

    [Fact]
    public void List_SkipsAnEntryWhoseRecordPointsOutsideThePlayer()
    {
        var entry = TrashLoose();
        string record = Path.Combine(Path.GetDirectoryName(entry.LocalFile)!, "entry.json");
        File.WriteAllText(record, File.ReadAllText(record).Replace("\\\\MUSIC\\\\Loose.mp3", "\\\\MUSIC\\\\..\\\\..\\\\Loose.mp3", StringComparison.Ordinal));

        Assert.Empty(_bench.Trash.List());
        Assert.Contains(_bench.Log.Lines, l => l.Contains("record is invalid", StringComparison.Ordinal));
    }

    [Fact]
    public void List_SkipsAnEntryWithAMissingCopy()
    {
        var entry = TrashLoose();
        File.Delete(entry.LocalFile);

        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void List_SkipsBrokenJson()
    {
        var entry = TrashLoose();
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(entry.LocalFile)!, "entry.json"), "{ not json");

        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void Remove_DeletesTheEntryAndAnEmptyDayFolder()
    {
        var entry = TrashLoose();

        _bench.Trash.Remove(entry);

        Assert.Empty(Directory.EnumerateFileSystemEntries(_bench.Trash.Root));
    }

    [Fact]
    public void Purge_RemovesDayFoldersOlderThan30Days_KeepsTheRest()
    {
        TrashLoose();
        _bench.Time.Now = _bench.Time.Now.AddDays(30);
        Assert.Equal(0, _bench.Trash.Purge());
        Assert.Single(_bench.Trash.List());

        _bench.Time.Now = _bench.Time.Now.AddDays(1);
        Assert.Equal(1, _bench.Trash.Purge());
        Assert.Empty(_bench.Trash.List());
    }

    [Fact]
    public void Purge_LeavesFoldersItDidNotMake()
    {
        Directory.CreateDirectory(Path.Combine(_bench.Trash.Root, "keep me"));
        _bench.Time.Now = _bench.Time.Now.AddYears(5);

        _bench.Trash.Purge();

        Assert.True(Directory.Exists(Path.Combine(_bench.Trash.Root, "keep me")));
    }

    [Fact]
    public void Purge_WithoutTrashFolder_DoesNothing() => Assert.Equal(0, _bench.Trash.Purge());
}
