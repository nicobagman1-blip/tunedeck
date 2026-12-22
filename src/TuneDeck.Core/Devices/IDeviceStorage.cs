namespace TuneDeck.Core.Devices;

/// <summary>
/// Access to the storage of an opened player (ADR 0002). Paths are relative to the storage root,
/// use backslashes and start with one: <c>\</c> is the root, <c>\MUSIC</c> a folder in it.
/// Implementations throw <see cref="DeviceException"/> for any device failure.
/// The write operations do no safety checks of their own: callers go through
/// the checks in <c>TuneDeck.Core.Transfers</c>, which vet every change first (ADR 0004).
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

    /// <summary>
    /// Allows the write operations below until the returned scope is disposed. Outside a scope they
    /// throw <see cref="InvalidOperationException"/>, so the player is opened for writing only while a
    /// change is being made (least privilege, threat model T4).
    /// </summary>
    IDisposable AllowWrites();

    /// <summary>Copies a stream to a new file. The file must not exist yet; its folder must.</summary>
    /// <param name="content">Content to copy, read to the end; its <see cref="Stream.Length"/> must be known.</param>
    /// <param name="path">Path of the new file.</param>
    void Upload(Stream content, string path);

    /// <summary>Creates one folder. Its parent must exist.</summary>
    /// <param name="path">Path of the new folder.</param>
    void CreateFolder(string path);

    /// <summary>Deletes one file. Permanent: callers put it in the trash first.</summary>
    /// <param name="path">File path.</param>
    void DeleteFile(string path);

    /// <summary>Deletes one empty folder.</summary>
    /// <param name="path">Folder path.</param>
    void DeleteFolder(string path);

    /// <summary>Renames a file or folder within its folder.</summary>
    /// <param name="path">Path of the file or folder.</param>
    /// <param name="newName">New name; one safe path segment.</param>
    void Rename(string path, string newName);
}
