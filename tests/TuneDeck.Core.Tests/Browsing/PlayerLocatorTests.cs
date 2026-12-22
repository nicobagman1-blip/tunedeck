using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tests.Fakes;

namespace TuneDeck.Core.Tests.Browsing;

public class PlayerLocatorTests
{
    private readonly ListLog _log = new();

    private IDeviceStorage? Locate(FakeDiscovery discovery) =>
        PlayerLocator.OpenPlayer(discovery, discovery.ListDevices(), _log);

    [Fact]
    public void PicksTheDeviceWithACapabilityFile_OverAPhone()
    {
        var discovery = new FakeDiscovery { Plugged = { Players.Phone, () => Players.Walkman() } };

        using IDeviceStorage? player = Locate(discovery);

        Assert.Equal("walkman-1", player?.Device.Id);
        Assert.True(discovery.Opened.Single(s => s.Device.Id == "phone-1").IsDisposed);
    }

    [Fact]
    public void FallsBackToAWalkmanByName_WhenNoCapabilityFile()
    {
        var discovery = new FakeDiscovery
        {
            Plugged = { Players.Phone, () => new FakeStorage("WALKMAN NW-A55", "walkman-2", string.Empty).AddFolder("\\MUSIC") },
        };

        using IDeviceStorage? player = Locate(discovery);

        Assert.Equal("walkman-2", player?.Device.Id);
    }

    [Fact]
    public void OnlyNonPlayers_GiveNull()
    {
        var discovery = new FakeDiscovery { Plugged = { Players.Phone } };

        Assert.Null(Locate(discovery));
        Assert.All(discovery.Opened, s => Assert.True(s.IsDisposed));
    }

    [Fact]
    public void NoDevices_GiveNull() => Assert.Null(Locate(new FakeDiscovery()));

    [Fact]
    public void ADeviceThatFailsToOpen_IsSkippedAndLogged()
    {
        var discovery = new FakeDiscovery { Plugged = { Players.Phone, () => Players.Walkman() }, FailingIds = { "phone-1" } };

        using IDeviceStorage? player = Locate(discovery);

        Assert.Equal("walkman-1", player?.Device.Id);
        Assert.Contains(_log.Lines, l => l.StartsWith("ERROR", StringComparison.Ordinal) && l.Contains("Pixel 9", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("WALKMAN NWZ-B172F", "", true)]
    [InlineData("Walkman", "", true)]
    [InlineData("Player", "Sony Corporation", true)]
    [InlineData("Pixel 9", "Google", false)]
    public void LooksLikeWalkman_ByNameOrManufacturer(string name, string manufacturer, bool expected) =>
        Assert.Equal(expected, PlayerLocator.LooksLikeWalkman(new DeviceInfo("x", name, manufacturer)));
}
