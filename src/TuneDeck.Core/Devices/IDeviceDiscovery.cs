namespace TuneDeck.Core.Devices;

/// <summary>Finds plugged-in portable devices and opens them.</summary>
public interface IDeviceDiscovery
{
    /// <summary>Lists the portable devices currently plugged in.</summary>
    IReadOnlyList<DeviceInfo> ListDevices();

    /// <summary>Opens a device's storage, read-only until <see cref="IDeviceStorage.AllowWrites"/>. The caller disposes it.</summary>
    /// <param name="device">A device from <see cref="ListDevices"/>.</param>
    IDeviceStorage Open(DeviceInfo device);
}
