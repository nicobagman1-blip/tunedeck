using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Transfers;

/// <summary>Copies a file from the player to the PC and verifies the size before anything relies on it.</summary>
internal static class DeviceDownload
{
    /// <summary>
    /// Copies <paramref name="devicePath"/> to a new local file. If the copy fails or its size differs
    /// from <paramref name="expectedSize"/>, the local file is removed and a <see cref="DeviceException"/> thrown.
    /// </summary>
    public static void ToFile(IDeviceStorage storage, string devicePath, string localFile, long expectedSize)
    {
        try
        {
            long copied;
            using (Stream source = storage.OpenRead(devicePath))
            using (var target = new FileStream(localFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(target);
                target.Flush(flushToDisk: true);
                copied = target.Length;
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
