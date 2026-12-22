using TuneDeck.Core.Tests.Fakes;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Transfers;

public sealed class StagingFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tunedeck-tests", Guid.NewGuid().ToString("N"));
    private readonly ListLog _log = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Dispose_RemovesTheFolderAndItsFiles()
    {
        string path;
        using (StagingFolder staging = StagingFolder.Create(_root, _log))
        {
            path = staging.Path;
            File.WriteAllText(staging.FileFor("Song.mp3"), "x");
        }

        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void FileFor_StaysInsideTheFolder()
    {
        using StagingFolder staging = StagingFolder.Create(_root, _log);

        Assert.Equal(staging.Path, Path.GetDirectoryName(staging.FileFor("Song.mp3")));
        Assert.Throws<ArgumentException>(() => staging.FileFor("..\\..\\evil.mp3"));
    }

    [Fact]
    public void Purge_RemovesOnlyOldStagingFolders()
    {
        var time = new ManualTime(DateTimeOffset.UtcNow);
        string old = Folder(Guid.NewGuid().ToString("N"), DateTime.UtcNow.AddDays(-2));
        string fresh = Folder(Guid.NewGuid().ToString("N"), DateTime.UtcNow);
        string other = Folder("not-staging", DateTime.UtcNow.AddDays(-2));

        int removed = StagingFolder.Purge(_root, time, _log);

        Assert.Equal(1, removed);
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(fresh));
        Assert.True(Directory.Exists(other));
    }

    [Fact]
    public void Purge_MissingRoot_DoesNothing() =>
        Assert.Equal(0, StagingFolder.Purge(_root, new ManualTime(DateTimeOffset.UtcNow), _log));

    private string Folder(string name, DateTime created)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "copy.mp3"), "x");
        Directory.SetCreationTimeUtc(path, created);
        return path;
    }
}
