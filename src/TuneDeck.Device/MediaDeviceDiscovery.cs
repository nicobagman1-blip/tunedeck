using MediaDevices;
using TuneDeck.Core.Devices;

namespace TuneDeck.Device;

/// <summary>Finds portable devices through Windows Portable Devices, using MediaDevices (ADR 0002).</summary>
public sealed class MediaDeviceDiscovery : IDeviceDiscovery
{
    /// <inheritdoc/>
    public IReadOnlyList<DeviceInfo> ListDevices() => Guard.Run("listing portable devices", () =>
    {
        var devices = new List<DeviceInfo>();
        foreach (MediaDevice device in MediaDeviceManager.Instance.GetDevices() ?? [])
        {
            using (device)
            {
                devices.Add(Describe(device));
            }
        }

        return devices;
    });

    /// <inheritdoc/>
    public IDeviceStorage Open(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return Guard.Run($"opening '{device.FriendlyName}'", () =>
        {
            MediaDevice? match = null;
            foreach (MediaDevice candidate in MediaDeviceManager.Instance.GetDevices() ?? [])
            {
                if (match is null && candidate.DeviceId == device.Id)
                {
                    match = candidate;
                }
                else
                {
                    candidate.Dispose();
                }
            }

            if (match is null)
            {
                throw new DeviceException($"Device '{device.FriendlyName}' is no longer plugged in.");
            }

            try
            {
                // Read-only until a change asks for write access (MediaDeviceStorage.AllowWrites).
                match.Connect(MediaDeviceAccess.GenericRead, MediaDeviceShare.Read, enableCache: true);
                MediaDriveInfo drive = match.GetDrives()?.FirstOrDefault()
                    ?? throw new DeviceException($"Device '{device.FriendlyName}' shows no storage.");
                return new MediaDeviceStorage(match, Describe(match), drive.Name ?? throw new DeviceException("Storage has no name."));
            }
            catch
            {
                match.Dispose();
                throw;
            }
        });
    }

    private static DeviceInfo Describe(MediaDevice device) =>
        new(device.DeviceId ?? string.Empty, device.FriendlyName ?? string.Empty, device.Manufacturer ?? string.Empty);
}
