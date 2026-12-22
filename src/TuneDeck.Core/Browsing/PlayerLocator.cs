using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;

namespace TuneDeck.Core.Browsing;

/// <summary>Picks the player among the plugged-in portable devices (phones and cameras are skipped).</summary>
public static class PlayerLocator
{
    /// <summary>
    /// Opens the first device with a capability file in its root; failing that, the first whose
    /// name or manufacturer says Walkman or Sony. Returns null if none qualifies.
    /// A device that fails to open is logged and skipped, so a locked phone cannot hide the player.
    /// </summary>
    /// <param name="discovery">Device discovery.</param>
    /// <param name="devices">Devices to consider, from <see cref="IDeviceDiscovery.ListDevices"/>.</param>
    /// <param name="log">Log for skipped devices.</param>
    public static IDeviceStorage? OpenPlayer(IDeviceDiscovery discovery, IReadOnlyList<DeviceInfo> devices, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(log);

        DeviceInfo? fallback = null;
        foreach (DeviceInfo device in devices)
        {
            IDeviceStorage? storage = null;
            try
            {
                storage = discovery.Open(device);
                bool hasCapabilityFile = storage.ListFolder(DevicePath.Root).Any(e =>
                    !e.IsFolder && string.Equals(e.Name, CapabilityParser.FileName, StringComparison.OrdinalIgnoreCase));
                if (hasCapabilityFile)
                {
                    IDeviceStorage found = storage;
                    storage = null;
                    return found;
                }
            }
            catch (DeviceException ex)
            {
                log.Failure($"Skipped device '{device.FriendlyName}': it could not be opened.", ex);
                continue;
            }
            finally
            {
                storage?.Dispose();
            }

            if (fallback is null && LooksLikeWalkman(device))
            {
                fallback = device;
            }
        }

        return fallback is null ? null : discovery.Open(fallback);
    }

    /// <summary>True if the device names itself a Walkman or comes from Sony.</summary>
    /// <param name="device">The device.</param>
    public static bool LooksLikeWalkman(DeviceInfo device) =>
        device.FriendlyName.Contains("WALKMAN", StringComparison.OrdinalIgnoreCase)
        || device.Manufacturer.Contains("Sony", StringComparison.OrdinalIgnoreCase);
}
