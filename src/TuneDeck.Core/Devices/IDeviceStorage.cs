namespace TuneDeck.Core.Devices;

/// <summary>
/// Read-only access to the storage of an opened player (ADR 0002). Paths are relative to the storage
/// root, use backslashes and start with one: <c>\</c> is the root, <c>\MUSIC</c> a folder in it.
/// Implementations throw <see cref="DeviceException"/> for any device failure.
/// </summary>
public interface IDeviceStorage : IDisposable
{
    /// <summary>The device this storage belongs to.</summary>
    DeviceInfo Device { get; }

    /// <summary>Lists the files and folders directly inside a folder.</summary>
    /// <param name="path">Folder path, such as <c>\</c> or <c>\MUSIC\Artist</c>.</param>
    IReadOnlyList<DeviceEntry> ListFolder(string path);

    /// <summary>Reads total and free space.</summary>
    StorageSpace GetSpace();

    /// <summary>Opens a file for reading. The caller disposes the stream.</summary>
    /// <param name="path">File path, such as <c>\capability_00.xml</c>.</param>
    Stream OpenRead(string path);
}
