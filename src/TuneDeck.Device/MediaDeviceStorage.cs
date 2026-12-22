using MediaDevices;
using TuneDeck.Core.Devices;

namespace TuneDeck.Device;

/// <summary>
/// <see cref="IDeviceStorage"/> over one storage of a connected device. TuneDeck paths are relative to
/// the storage, so <c>\MUSIC</c> maps to <c>\Storage Media\MUSIC</c> on the device. The device is
/// connected read-only; <see cref="AllowWrites"/> reconnects it with write access for one change.
/// </summary>
internal sealed class MediaDeviceStorage(MediaDevice device, DeviceInfo info, string storageRoot) : IDeviceStorage
{
    private readonly string _root = storageRoot.TrimEnd('\\');
    private bool _writable;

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
        Stream stream = file.OpenRead() ?? throw new DeviceException($"File could not be opened: {path}");
        return new GuardedStream(stream, path);
    });

    public IDisposable AllowWrites()
    {
        if (_writable)
        {
            throw new InvalidOperationException("Writes are already allowed.");
        }

        Guard.Run("opening the player for writing", () =>
        {
            Reconnect(MediaDeviceAccess.GenericRead | MediaDeviceAccess.GenericWrite);
            return true;
        });
        _writable = true;
        return new WriteScope(this);
    }

    public void Upload(Stream content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        Write($"uploading '{path}'", () => device.UploadFile(content, ToDevicePath(path)));
    }

    public void CreateFolder(string path) =>
        Write($"creating folder '{path}'", () => device.CreateDirectory(ToDevicePath(path)));

    public void DeleteFile(string path) =>
        Write($"deleting '{path}'", () => device.DeleteFile(ToDevicePath(path)));

    // Not recursive: the caller has already emptied the folder through the trash.
    public void DeleteFolder(string path) =>
        Write($"deleting folder '{path}'", () => device.DeleteDirectory(ToDevicePath(path), recursive: false));

    public void Rename(string path, string newName) =>
        Write($"renaming '{path}'", () => device.Rename(ToDevicePath(path), newName));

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

    private void Write(string action, Action body)
    {
        if (!_writable)
        {
            throw new InvalidOperationException("Writes are not allowed outside AllowWrites.");
        }

        Guard.Run(action, () =>
        {
            body();
            return true;
        });
    }

    // A reconnect also drops the library's folder cache, so reads after a change see the new state.
    // Writes run without the cache: it is not known to follow changes made through it.
    private void Reconnect(MediaDeviceAccess access)
    {
        if (device.IsConnected)
        {
            device.Disconnect();
        }

        bool reading = access == MediaDeviceAccess.GenericRead;
        device.Connect(access, MediaDeviceShare.Read, enableCache: reading);
    }

    private void EndWrites()
    {
        _writable = false;
        try
        {
            Guard.Run("returning the player to read-only", () =>
            {
                Reconnect(MediaDeviceAccess.GenericRead);
                return true;
            });
        }
        catch (DeviceException)
        {
            // Unplugged mid-change: the next read fails and the connection is reset there.
        }
    }

    private string ToDevicePath(string path)
    {
        string relative = path.Trim('\\');
        return relative.Length == 0 ? _root + "\\" : _root + "\\" + relative;
    }

    private sealed class WriteScope(MediaDeviceStorage owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                owner.EndWrites();
            }
        }
    }
}
