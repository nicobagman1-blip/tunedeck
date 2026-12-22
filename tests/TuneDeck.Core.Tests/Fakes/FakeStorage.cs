using System.Text;
using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Tests.Fakes;

/// <summary>An in-memory player. Folders are implied by file paths or added explicitly.</summary>
public sealed class FakeStorage : IDeviceStorage
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _folders = new(StringComparer.Ordinal) { "\\" };

    public FakeStorage(string name = "WALKMAN NWZ-B172F", string id = "walkman-1", string manufacturer = "Sony")
    {
        Device = new DeviceInfo(id, name, manufacturer);
    }

    public DeviceInfo Device { get; }

    public StorageSpace Space { get; set; } = new(2_040_109_465, 1_000_000_000);

    public bool IsDisposed { get; private set; }

    /// <summary>When set, every call throws as if the player had been unplugged.</summary>
    public bool Unplugged { get; set; }

    /// <summary>When set, reading the storage space fails like an unplug halfway through a read.</summary>
    public bool SpaceFails { get; set; }

    /// <summary>Extra listing entries, for names a real device could report but the fake cannot store.</summary>
    public List<(string Folder, DeviceEntry Entry)> RawEntries { get; } = [];

    public FakeStorage AddFile(string path, long size = 1000) => AddFile(path, new byte[size]);

    public FakeStorage AddFile(string path, string content) => AddFile(path, Encoding.UTF8.GetBytes(content));

    public FakeStorage AddFile(string path, byte[] content)
    {
        _files[path] = content;
        AddFolder(Parent(path));
        return this;
    }

    public FakeStorage AddFolder(string path)
    {
        string trimmed = "\\" + path.Trim('\\');
        while (trimmed != "\\" && _folders.Add(trimmed))
        {
            trimmed = Parent(trimmed);
        }

        return this;
    }

    public IReadOnlyList<DeviceEntry> ListFolder(string path)
    {
        ThrowIfUnusable();
        string folder = path == "\\" ? "\\" : "\\" + path.Trim('\\');
        if (!_folders.Contains(folder))
        {
            throw new DeviceException($"Folder not found: {path}");
        }

        var entries = _folders.Where(f => f != "\\" && Parent(f) == folder)
            .Select(f => new DeviceEntry(Name(f), IsFolder: true, Size: 0))
            .Concat(_files.Where(f => Parent(f.Key) == folder)
                .Select(f => new DeviceEntry(Name(f.Key), IsFolder: false, f.Value.LongLength)))
            .Concat(RawEntries.Where(r => r.Folder == folder).Select(r => r.Entry));
        return entries.ToList();
    }

    public StorageSpace GetSpace()
    {
        ThrowIfUnusable();
        return SpaceFails ? throw new DeviceException("Unplugged during read.") : Space;
    }

    public Stream OpenRead(string path)
    {
        ThrowIfUnusable();
        return _files.TryGetValue(path, out byte[]? content)
            ? new MemoryStream(content, writable: false)
            : throw new DeviceException($"File not found: {path}");
    }

    public void Dispose() => IsDisposed = true;

    private void ThrowIfUnusable()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (Unplugged)
        {
            throw new DeviceException("The device was unplugged.");
        }
    }

    private static string Parent(string path)
    {
        int cut = path.TrimEnd('\\').LastIndexOf('\\');
        return cut <= 0 ? "\\" : path[..cut];
    }

    private static string Name(string path) => path.TrimEnd('\\')[(path.TrimEnd('\\').LastIndexOf('\\') + 1)..];
}
