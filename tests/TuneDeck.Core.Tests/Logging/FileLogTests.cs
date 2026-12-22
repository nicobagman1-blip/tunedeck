using TuneDeck.Core.Logging;

namespace TuneDeck.Core.Tests.Logging;

public sealed class FileLogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"tunedeck-log-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private FileLog NewLog() =>
        new(_directory, new FixedTime(new DateTimeOffset(2026, 12, 22, 9, 30, 0, TimeSpan.Zero)));

    [Fact]
    public void WritesOneFilePerDay_WithTimeLevelAndMessage()
    {
        FileLog log = NewLog();

        log.Info("Connected.");
        log.Failure("Reading failed.", new InvalidOperationException("boom"));

        Assert.Equal(Path.Combine(_directory, "tunedeck-20261222.log"), log.CurrentFile);
        string text = File.ReadAllText(log.CurrentFile);
        Assert.Contains("2026-12-22T09:30:00.000Z INFO  Connected.", text, StringComparison.Ordinal);
        Assert.Contains("ERROR Reading failed.", text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: boom", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FileHasNoByteOrderMark()
    {
        FileLog log = NewLog();
        log.Info("x");
        Assert.NotEqual(0xEF, File.ReadAllBytes(log.CurrentFile)[0]);
    }

    [Fact]
    public void UnwritableFolder_DoesNotThrow()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_directory)!);
        File.WriteAllText(_directory, "a file where the folder should be");
        try
        {
            NewLog().Info("lost");
        }
        finally
        {
            File.Delete(_directory);
        }
    }

    [Fact]
    public void DefaultDirectory_IsUnderLocalAppData() =>
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TuneDeck", "logs"),
            FileLog.DefaultDirectory);
}
