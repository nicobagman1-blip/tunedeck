using TuneDeck.App.ViewModels;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.App.Tests;

/// <summary>The Tidy up window's logic: scanning, re-planning when the options change, and every way a scan can stop.</summary>
public sealed class TidyViewModelTests : IDisposable
{
    private const string Noisy = "\\MUSIC\\Ed Sheeran - Perfect (Official Video).mp3";
    private const string Second = "\\MUSIC\\Adele - Hello [Lyrics].mp3";

    private readonly Bench _bench = new(new FakeStorage()
        .AddFile("\\capability_00.xml", Players.Nwz172fCapability)
        .AddFile(Noisy, 10)
        .AddFile(Second, 10));

    public void Dispose() => _bench.Dispose();

    private TidyViewModel Tidy(Func<string, SongTags> readTags)
    {
        var player = new DeviceSnapshot(_bench.Player.Device, _bench.Capability, new StorageSpace(100, 50), []);
        FolderNode tree = new DeviceBrowser(_bench.Player).BuildTree(_bench.Capability.MusicRoot)!;
        return new TidyViewModel(player, tree, tree, readTags, _bench.Log);
    }

    [Fact]
    public async Task Scan_ShowsThePreview()
    {
        using TidyViewModel tidy = Tidy(_ => SongTags.Empty);
        Assert.True(tidy.ShowScan);
        Assert.Equal(2, tidy.Total);

        await tidy.ScanAsync();

        Assert.True(tidy.HasPreview);
        Assert.False(tidy.ShowScan);
        Assert.False(tidy.IsScanning);
        Assert.Equal(string.Empty, tidy.Status);
        Assert.Contains("\\MUSIC\\Ed Sheeran\\Singles\\Perfect.mp3", tidy.Preview!.Rows.Select(r => r.NewPath));
        Assert.Empty(_bench.Player.Writes);
    }

    [Fact]
    public async Task TurningOffArrange_KeepsSongsInTheirFolder()
    {
        using TidyViewModel tidy = Tidy(_ => SongTags.Empty);
        await tidy.ScanAsync();

        tidy.Arrange = false;

        Assert.Contains("\\MUSIC\\Ed Sheeran - Perfect.mp3", tidy.Preview!.Rows.Select(r => r.NewPath));
        Assert.DoesNotContain(tidy.Preview.Rows, r => r.NewPath.Contains("Singles", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TurningOffBoth_LeavesNothingToApply()
    {
        using TidyViewModel tidy = Tidy(_ => SongTags.Empty);
        await tidy.ScanAsync();

        tidy.Arrange = false;
        tidy.CleanUp = false;

        Assert.Empty(tidy.Preview!.Rows);
        Assert.False(tidy.Preview.HasChosen);
    }

    [Fact]
    public async Task Stop_EndsTheScan_WithoutAPreview()
    {
        TidyViewModel? tidy = null;
        tidy = Tidy(_ =>
        {
            tidy!.Cancel();
            return SongTags.Empty;
        });
        using (tidy)
        {
            await tidy.ScanAsync();

            Assert.Equal("Stopped. Nothing was changed.", tidy.Status);
            Assert.False(tidy.HasPreview);
            Assert.False(tidy.IsScanning);
        }
    }

    [Fact]
    public async Task PlayerFailure_IsReported_AndLogged()
    {
        using TidyViewModel tidy = Tidy(_ => throw new DeviceException("Device failure while reading."));

        await tidy.ScanAsync();

        Assert.Equal(TransferQueue.DeviceFailed + " Nothing was changed.", tidy.Status);
        Assert.False(tidy.HasPreview);
        Assert.Contains(_bench.Log.Lines, l => l.StartsWith("ERROR", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnexpectedFailure_ShowsAGenericMessage_WithoutDetails()
    {
        using TidyViewModel tidy = Tidy(_ => throw new InvalidOperationException("internal detail"));

        await tidy.ScanAsync();

        Assert.Equal(TransferQueue.UnexpectedFailure, tidy.Status);
        Assert.DoesNotContain("internal detail", tidy.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASongThatCantBeRead_IsLeftWithItsReason()
    {
        using TidyViewModel tidy = Tidy(path => path == Second ? throw new TransferRefusedException("Too large to read.") : SongTags.Empty);

        await tidy.ScanAsync();

        SongLeftAssert(tidy, Second, "Too large to read.");
    }

    private static void SongLeftAssert(TidyViewModel tidy, string path, string reason)
    {
        Assert.Contains(tidy.Preview!.Left, l => l.Path == path && l.Reason == reason);
        Assert.DoesNotContain(tidy.Preview.Rows, r => r.OldPath == path);
    }
}
