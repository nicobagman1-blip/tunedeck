using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// Uploads go to a temporary name and are renamed when complete (threat model T5), so a file cut short
/// by an unplug is recognisable. Such files are hidden from the tree and removed on the next connect.
/// </summary>
public static class PartialFiles
{
    /// <summary>Prefix of an upload in progress. It keeps the extension, so the player accepts the file.</summary>
    public const string Prefix = "~tdpart~";

    /// <summary>True if the name is an upload that never finished.</summary>
    /// <param name="name">File name.</param>
    public static bool IsPartial(string name) => name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The temporary name used while uploading a file.</summary>
    /// <param name="name">Final file name.</param>
    public static string TempName(string name) => Prefix + name;

    /// <summary>
    /// Finds and deletes partial uploads anywhere on the player, skipping protected files and unsafe
    /// names. Failures are logged, never thrown: a leftover must not stop the player from connecting.
    /// </summary>
    /// <param name="storage">The opened storage.</param>
    /// <param name="log">Where removals and failures are recorded.</param>
    /// <returns>How many partial files were removed.</returns>
    public static int RemoveLeftovers(IDeviceStorage storage, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            List<string> found = [];
            Collect(storage, DevicePath.Root, 0, found);
            if (found.Count == 0)
            {
                return 0;
            }

            using (storage.AllowWrites())
            {
                foreach (string path in found)
                {
                    storage.DeleteFile(path);
                    log.Info($"Removed unfinished upload '{path}'.");
                }
            }

            return found.Count;
        }
        catch (DeviceException ex)
        {
            log.Failure("Removing unfinished uploads failed; they stay hidden and are tried again on the next connect.", ex);
            return 0;
        }
    }

    private static void Collect(IDeviceStorage storage, string folder, int depth, List<string> found)
    {
        if (depth >= DeviceBrowser.MaxTreeDepth)
        {
            return;
        }

        foreach (DeviceEntry entry in storage.ListFolder(folder))
        {
            if (!DevicePath.IsSafeName(entry.Name) || ProtectedFiles.IsProtected(folder, entry.Name))
            {
                continue;
            }

            string path = DevicePath.Combine(folder, entry.Name);
            if (entry.IsFolder)
            {
                Collect(storage, path, depth + 1, found);
            }
            else if (IsPartial(entry.Name))
            {
                found.Add(path);
            }
        }
    }
}
