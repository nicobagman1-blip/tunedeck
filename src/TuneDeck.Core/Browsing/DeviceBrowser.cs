using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Browsing;

/// <summary>
/// Read-only view of a player's storage: lists folders without protected or unsafe entries,
/// builds the tab trees and reads the capability file.
/// </summary>
/// <param name="storage">The opened storage; not disposed by the browser.</param>
public sealed class DeviceBrowser(IDeviceStorage storage)
{
    /// <summary>Folder levels read below an area's folder; well past the player's own limit of 6.</summary>
    public const int MaxTreeDepth = 16;

    /// <summary>Lists a folder, folders first, without protected system files, unsafe names or unfinished uploads.</summary>
    /// <param name="path">Folder path.</param>
    public IReadOnlyList<DeviceEntry> ListFolder(string path) =>
        storage.ListFolder(path)
            .Where(e => DevicePath.IsSafeName(e.Name)
                && !ProtectedFiles.IsProtected(path, e.Name)
                && !(PartialFiles.IsPartial(e.Name) && !e.IsFolder))
            .OrderByDescending(e => e.IsFolder)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Finds a folder by path, ignoring case; returns its path as the device spells it, or null.</summary>
    /// <param name="path">Path such as <c>\MUSIC\</c>.</param>
    public string? ResolveFolder(string path)
    {
        string current = DevicePath.Root;
        foreach (string segment in DevicePath.Segments(path))
        {
            DeviceEntry? match = ListFolder(current)
                .FirstOrDefault(e => e.IsFolder && string.Equals(e.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                return null;
            }

            current = DevicePath.Combine(current, match.Name);
        }

        return current;
    }

    /// <summary>Builds the tree under a folder, or returns null if the folder does not exist.</summary>
    /// <param name="path">Folder path, any case.</param>
    public FolderNode? BuildTree(string path)
    {
        string? resolved = ResolveFolder(path);
        if (resolved is null)
        {
            return null;
        }

        IReadOnlyList<string> segments = DevicePath.Segments(resolved);
        string name = segments.Count == 0 ? DevicePath.Root : segments[^1];
        return BuildFolder(name, resolved, depth: 0);
    }

    /// <summary>Reads the capability file from the storage root; defaults if it is missing or broken.</summary>
    public DeviceCapability ReadCapability()
    {
        DeviceEntry? file = storage.ListFolder(DevicePath.Root)
            .FirstOrDefault(e => !e.IsFolder && string.Equals(e.Name, CapabilityParser.FileName, StringComparison.OrdinalIgnoreCase));
        if (file is null)
        {
            return CapabilityParser.Parse(null);
        }

        if (file.Size > CapabilityParser.MaxFileBytes)
        {
            return DeviceCapability.Defaults(CapabilitySource.DefaultsFileInvalid, "capability file larger than the size limit");
        }

        using Stream content = storage.OpenRead(DevicePath.Combine(DevicePath.Root, file.Name));
        return CapabilityParser.Parse(content);
    }

    /// <summary>Reads everything the UI shows about the player.</summary>
    public DeviceSnapshot Load()
    {
        DeviceCapability capability = ReadCapability();
        StorageSpace space = storage.GetSpace();
        ContentArea[] areas = ContentArea.All(capability)
            .Select(area => new ContentArea(area.Title, area.Path, BuildTree(area.Path)))
            .ToArray();
        return new DeviceSnapshot(storage.Device, capability, space, areas);
    }

    private FolderNode BuildFolder(string name, string path, int depth)
    {
        if (depth >= MaxTreeDepth)
        {
            return new FolderNode(name, path, IsFolder: true, Size: 0, Children: [], ChildrenOmitted: true);
        }

        List<FolderNode> children = ListFolder(path)
            .Select(entry =>
            {
                string childPath = DevicePath.Combine(path, entry.Name);
                return entry.IsFolder
                    ? BuildFolder(entry.Name, childPath, depth + 1)
                    : new FolderNode(entry.Name, childPath, IsFolder: false, Math.Max(0, entry.Size), Children: []);
            })
            .ToList();
        return new FolderNode(name, path, IsFolder: true, children.Sum(c => c.Size), children);
    }
}
