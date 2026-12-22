using MediaDevices;
using TuneDeck.Core.Devices;

namespace TuneDeck.Device;

/// <summary>
/// Read-only <see cref="IDeviceStorage"/> over one storage of a connected device. TuneDeck paths are
/// relative to the storage, so <c>\MUSIC</c> maps to <c>\Storage Media\MUSIC</c> on the device.
/// </summary>
internal sealed class MediaDeviceStorage(MediaDevice device, DeviceInfo info, string storageRoot) : IDeviceStorage
{
    private readonly string _root = storageRoot.TrimEnd('\\');

    public DeviceInfo Device { get; } = info;

    public IReadOnlyList<DeviceEntry> ListFolder(string path) => Guard.Run($"listing '{path}'", () =>
    {
        MediaDirectoryInfo folder = device.GetDirectoryInfo(ToDevicePath(path))
            ?? throw new DeviceException($"Folder not found: {path}");
        return folder.EnumerateFileSystemInfos()
            .Select(entry => entry is MediaDirectoryInfo
                ? new DeviceEntry(entry.Name ?? string.Empty, IsFolder: true, Size: 0)
                : new DeviceEntry(entry.Name ?? string.Empty, IsFolder: false, (long)entry.Length))
            .ToList();
    });

    public StorageSpace GetSpace() => Guard.Run("reading storage space", () =>
    {
        MediaDriveInfo drive = device.GetDrives()?.FirstOrDefault(d => string.Equals(d.Name?.TrimEnd('\\'), _root, StringComparison.OrdinalIgnoreCase))
            ?? throw new DeviceException("Storage is no longer available.");
        return new StorageSpace(drive.TotalSize, drive.AvailableFreeSpace);
    });

    public Stream OpenRead(string path) => Guard.Run($"opening '{path}'", () =>
    {
        MediaFileInfo file = device.GetFileInfo(ToDevicePath(path)) ?? throw new DeviceException($"File not found: {path}");
        return file.OpenRead() ?? throw new DeviceException($"File could not be opened: {path}");
    });

    public void Dispose()
    {
        try
        {
            if (device.IsConnected)
            {
                device.Disconnect();
            }
        }
        catch (Exception ex) when (Guard.IsDeviceFailure(ex))
        {
            // Already unplugged: nothing left to disconnect.
        }
        finally
        {
            device.Dispose();
        }
    }

    private string ToDevicePath(string path)
    {
        string relative = path.Trim('\\');
        return relative.Length == 0 ? _root + "\\" : _root + "\\" + relative;
    }
}
