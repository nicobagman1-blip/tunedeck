using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Transfers;

/// <summary>Copies a file from the player to the PC and verifies the size before anything relies on it.</summary>
internal static class DeviceDownload
{
    private const int BufferBytes = 81920;

    /// <summary>
    /// Copies <paramref name="devicePath"/> to a new local file; an existing file is never touched (the
    /// <see cref="IOException"/> from creating it is thrown as it is). If the copy fails or its size differs
    /// from <paramref name="expectedSize"/>, the new local file is removed and the error thrown.
    /// </summary>
    public static void ToFile(IDeviceStorage storage, string devicePath, string localFile, long expectedSize, IProgress<double>? progress = null)
    {
        var target = new FileStream(localFile, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        Into(storage, devicePath, target, expectedSize, progress);
    }

    /// <summary>
    /// Copies <paramref name="devicePath"/> into a local file the caller has just created, and closes it. On
    /// any failure, or a size other than <paramref name="expectedSize"/>, that file is removed and the error thrown.
    /// </summary>
    public static void Into(IDeviceStorage storage, string devicePath, FileStream target, long expectedSize, IProgress<double>? progress = null)
    {
        string localFile = target.Name;
        try
        {
            long copied = 0;
            using (target)
            using (Stream source = storage.OpenRead(devicePath))
            {
                byte[] buffer = new byte[BufferBytes];
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    target.Write(buffer, 0, read);
                    copied += read;
                    progress?.Report(expectedSize > 0 ? Math.Min(1, (double)copied / expectedSize) : 1);
                }

                target.Flush(flushToDisk: true);
            }

            if (copied != expectedSize || new FileInfo(localFile).Length != expectedSize)
            {
                throw new DeviceException($"Copy of '{devicePath}' has {copied} bytes; the player reported {expectedSize}.");
            }
        }
        catch
        {
            File.Delete(localFile);
            throw;
        }
    }
}
