using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Browsing;

/// <summary>What a <see cref="PlayerConnection.Refresh"/> changed.</summary>
public enum ConnectionChange
{
    /// <summary>Nothing changed: still connected to the same player, or still none.</summary>
    Unchanged,

    /// <summary>A player was found and read.</summary>
    Connected,

    /// <summary>The player was unplugged.</summary>
    Disconnected,

    /// <summary>Still connected; the player was read again after a change.</summary>
    Reread,
}

/// <summary>The outcome of a refresh.</summary>
/// <param name="Change">What changed.</param>
/// <param name="Snapshot">The connected player, or null when there is none.</param>
public sealed record RefreshResult(ConnectionChange Change, DeviceSnapshot? Snapshot);

/// <summary>
/// Keeps track of the connected player across plug and unplug. Thread-safe; call
/// <see cref="Refresh"/> off the UI thread whenever Windows reports a device change.
/// It also hands the player to the transfer queue, one change at a time.
/// </summary>
/// <param name="discovery">Device discovery.</param>
/// <param name="log">Log for connects, disconnects and skipped devices.</param>
public sealed class PlayerConnection(IDeviceDiscovery discovery, IAppLog log) : IPlayerSession, IDisposable
{
    private readonly Lock _gate = new();
    private IDeviceStorage? _storage;
    private DeviceSnapshot? _snapshot;

    /// <summary>
    /// Checks which devices are plugged in, drops a player that is gone and reads a newly found one.
    /// A newly found player is first cleared of unfinished uploads (threat model T5).
    /// Throws <see cref="DeviceException"/> if the device fails; the connection is then reset.
    /// </summary>
    /// <param name="reread">Read a still-connected player again, after changes were made to it.</param>
    public RefreshResult Refresh(bool reread = false)
    {
        lock (_gate)
        {
            try
            {
                IReadOnlyList<DeviceInfo> devices = discovery.ListDevices();
                if (_storage is not null)
                {
                    if (devices.Any(d => d.Id == _storage.Device.Id))
                    {
                        if (!reread)
                        {
                            return new RefreshResult(ConnectionChange.Unchanged, _snapshot);
                        }

                        _snapshot = new DeviceBrowser(_storage).Load();
                        return new RefreshResult(ConnectionChange.Reread, _snapshot);
                    }

                    log.Info($"Player '{_storage.Device.FriendlyName}' was unplugged.");
                    Reset();
                    return new RefreshResult(ConnectionChange.Disconnected, null);
                }

                IDeviceStorage? storage = PlayerLocator.OpenPlayer(discovery, devices, log);
                if (storage is null)
                {
                    return new RefreshResult(ConnectionChange.Unchanged, null);
                }

                _storage = storage;
                PartialFiles.RemoveLeftovers(storage, log);
                _snapshot = new DeviceBrowser(storage).Load();
                log.Info($"Connected to '{storage.Device.FriendlyName}'; capability: {_snapshot.Capability.Source}"
                    + (_snapshot.Capability.FallbackReason is { } reason ? $" ({reason})" : string.Empty) + ".");
                return new RefreshResult(ConnectionChange.Connected, _snapshot);
            }
            catch (DeviceException)
            {
                Reset();
                throw;
            }
        }
    }

    /// <inheritdoc/>
    public void Use(string deviceId, Action<IDeviceStorage, DeviceCapability> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate)
        {
            if (_storage is null || _snapshot is null || _storage.Device.Id != deviceId)
            {
                throw new DeviceException("The player the change was planned for is no longer connected.");
            }

            action(_storage, _snapshot.Capability);
        }
    }

    /// <summary>Closes the player, if any.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            Reset();
        }
    }

    private void Reset()
    {
        _storage?.Dispose();
        _storage = null;
        _snapshot = null;
    }
}
