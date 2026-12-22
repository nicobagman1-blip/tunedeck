namespace TuneDeck.Core.Devices;

/// <summary>Finds plugged-in portable devices and opens them read-only.</summary>
public interface IDeviceDiscovery
{
    /// <summary>Lists the portable devices currently plugged in.</summary>
    IReadOnlyList<DeviceInfo> ListDevices();

    /// <summary>Opens a device's storage read-only. The caller disposes it.</summary>
    /// <param name="device">A device from <see cref="ListDevices"/>.</param>
    IDeviceStorage Open(DeviceInfo device);
}
