using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tests.Fakes;

namespace TuneDeck.Core.Tests.Browsing;

public class PlayerConnectionTests
{
    private readonly ListLog _log = new();
    private readonly FakeDiscovery _discovery = new();

    [Fact]
    public void NoDevice_StaysUnchanged_WithoutSnapshot()
    {
        using var connection = new PlayerConnection(_discovery, _log);
        Assert.Equal(new RefreshResult(ConnectionChange.Unchanged, null), connection.Refresh());
    }

    [Fact]
    public void PluggingIn_Connects_AndReadsTheSnapshot()
    {
        using var connection = new PlayerConnection(_discovery, _log);
        connection.Refresh();
        _discovery.Plugged.Add(() => Players.Walkman());

        RefreshResult result = connection.Refresh();

        Assert.Equal(ConnectionChange.Connected, result.Change);
        Assert.Equal("WALKMAN NWZ-B172F", result.Snapshot?.Device.FriendlyName);
        Assert.Contains(_log.Lines, l => l.Contains("Connected", StringComparison.Ordinal));
    }

    [Fact]
    public void RefreshWhileStillPlugged_IsUnchanged_AndDoesNotReopen()
    {
        _discovery.Plugged.Add(() => Players.Walkman());
        using var connection = new PlayerConnection(_discovery, _log);
        DeviceSnapshot? first = connection.Refresh().Snapshot;

        RefreshResult second = connection.Refresh();

        Assert.Equal(ConnectionChange.Unchanged, second.Change);
        Assert.Same(first, second.Snapshot);
        Assert.Single(_discovery.Opened);
    }

    [Fact]
    public void Unplugging_Disconnects_AndClosesTheDevice()
    {
        _discovery.Plugged.Add(() => Players.Walkman());
        using var connection = new PlayerConnection(_discovery, _log);
        connection.Refresh();
        _discovery.Plugged.Clear();

        RefreshResult result = connection.Refresh();

        Assert.Equal(new RefreshResult(ConnectionChange.Disconnected, null), result);
        Assert.True(_discovery.Opened.Single().IsDisposed);
    }

    [Fact]
    public void ReplugAfterUnplug_ConnectsAgain()
    {
        _discovery.Plugged.Add(() => Players.Walkman());
        using var connection = new PlayerConnection(_discovery, _log);
        connection.Refresh();
        Func<FakeStorage> walkman = _discovery.Plugged[0];
        _discovery.Plugged.Clear();
        connection.Refresh();
        _discovery.Plugged.Add(walkman);

        Assert.Equal(ConnectionChange.Connected, connection.Refresh().Change);
    }

    [Fact]
    public void DeviceFailureWhileReading_ClosesTheDevice_AndRethrows()
    {
        _discovery.Plugged.Add(() => Failing(true));
        using var connection = new PlayerConnection(_discovery, _log);

        Assert.Throws<DeviceException>(connection.Refresh);
        Assert.True(_discovery.Opened.Single().IsDisposed);
    }

    [Fact]
    public void AfterAFailure_TheNextRefreshTriesAgain()
    {
        bool fail = true;
        _discovery.Plugged.Add(() => Failing(fail));
        using var connection = new PlayerConnection(_discovery, _log);
        Assert.Throws<DeviceException>(connection.Refresh);

        fail = false;

        Assert.Equal(ConnectionChange.Connected, connection.Refresh().Change);
    }

    [Fact]
    public void ListingFailure_Rethrows()
    {
        using var connection = new PlayerConnection(_discovery, _log);
        _discovery.ListFails = true;
        Assert.Throws<DeviceException>(connection.Refresh);
    }

    private static FakeStorage Failing(bool spaceFails)
    {
        FakeStorage storage = Players.Walkman();
        storage.SpaceFails = spaceFails;
        return storage;
    }
}
