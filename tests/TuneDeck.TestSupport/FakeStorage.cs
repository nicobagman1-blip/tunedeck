using System.Text;
using TuneDeck.Core.Devices;

namespace TuneDeck.TestSupport;

/// <summary>
/// An in-memory player. Folders are implied by file paths or added explicitly. Writes behave like the
/// real NWZ-B172F as probed in step 3: uploading over an existing name and deleting a non-empty folder fail.
/// </summary>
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

    /// <summary>Every write, as "Operation path", in order.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>True while a write scope is open.</summary>
    public bool WritesAllowed { get; private set; }

    /// <summary>How many write scopes were opened.</summary>
    public int WriteScopesOpened { get; private set; }

    /// <summary>The next upload stores half its content, then the player "unplugs".</summary>
    public bool UnplugMidUpload { get; set; }

    /// <summary>Uploads store one byte less than sent, like a corrupt transfer.</summary>
    public bool UploadsShort { get; set; }

    /// <summary>The next file read fails halfway, as if unplugged.</summary>
    public bool UnplugMidRead { get; set; }

    /// <summary>Reads return one byte less than the file holds, like a corrupt transfer.</summary>
    public bool ReadsShort { get; set; }

    /// <summary>Called before each write with the operation name and path; may throw or set <see cref="Unplugged"/>.</summary>
    public Action<string, string>? BeforeWrite { get; set; }

    public IReadOnlyCollection<string> Files => _files.Keys;

    public IReadOnlyCollection<string> Folders => _folders;

    public byte[] Content(string path) => _files[path];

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
        if (!_files.TryGetValue(path, out byte[]? content))
        {
            throw new DeviceException($"File not found: {path}");
        }

        if (UnplugMidRead)
        {
            UnplugMidRead = false;
            return new FailingStream(content, this);
        }

        return ReadsShort && content.Length > 0
            ? new MemoryStream(content[..^1], writable: false)
            : new MemoryStream(content, writable: false);
    }

    public IDisposable AllowWrites()
    {
        ThrowIfUnusable();
        if (WritesAllowed)
        {
            throw new InvalidOperationException("Writes are already allowed.");
        }

        WritesAllowed = true;
        WriteScopesOpened++;
        return new Scope(this);
    }

    public void Upload(Stream content, string path)
    {
        BeginWrite("Upload", path);
        if (_files.ContainsKey(path) || _folders.Contains(path))
        {
            throw new DeviceException($"File {path} already exists");
        }

        RequireFolder(Parent(path));
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        byte[] bytes = copy.ToArray();
        if (UnplugMidUpload)
        {
            UnplugMidUpload = false;
            _files[path] = bytes[..(bytes.Length / 2)];
            Unplugged = true;
            throw new DeviceException("The device was unplugged during the upload.");
        }

        _files[path] = UploadsShort && bytes.Length > 0 ? bytes[..^1] : bytes;
    }

    public void CreateFolder(string path)
    {
        BeginWrite("CreateFolder", path);
        if (_files.ContainsKey(path) || _folders.Contains(path))
        {
            throw new DeviceException($"{path} already exists");
        }

        RequireFolder(Parent(path));
        _folders.Add(path);
    }

    public void DeleteFile(string path)
    {
        BeginWrite("DeleteFile", path);
        if (!_files.Remove(path))
        {
            throw new DeviceException($"File not found: {path}");
        }
    }

    public void DeleteFolder(string path)
    {
        BeginWrite("DeleteFolder", path);
        RequireFolder(path);
        if (_folders.Any(f => Parent(f) == path && f != path) || _files.Keys.Any(f => Parent(f) == path))
        {
            throw new DeviceException($"Failed to delete {path}: not empty");
        }

        _folders.Remove(path);
    }

    public void Rename(string path, string newName)
    {
        BeginWrite("Rename", path);
        string target = Parent(path).TrimEnd('\\') + "\\" + newName;
        bool caseOnly = string.Equals(path, target, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && (_files.ContainsKey(target) || _folders.Contains(target)))
        {
            throw new DeviceException($"{target} already exists");
        }

        if (_files.Remove(path, out byte[]? content))
        {
            _files[target] = content;
            return;
        }

        RequireFolder(path);
        foreach (string folder in _folders.Where(f => f == path || f.StartsWith(path + "\\", StringComparison.Ordinal)).ToList())
        {
            _folders.Remove(folder);
            _folders.Add(target + folder[path.Length..]);
        }

        foreach (string file in _files.Keys.Where(f => f.StartsWith(path + "\\", StringComparison.Ordinal)).ToList())
        {
            _files.Remove(file, out byte[]? moved);
            _files[target + file[path.Length..]] = moved!;
        }
    }

    public void Dispose() => IsDisposed = true;

    /// <summary>Plugs the same player back in: its files are kept, the connection is new.</summary>
    public void Replug()
    {
        IsDisposed = false;
        Unplugged = false;
        WritesAllowed = false;
        BeforeWrite = null;
    }

    private void BeginWrite(string operation, string path)
    {
        ThrowIfUnusable();
        if (!WritesAllowed)
        {
            throw new InvalidOperationException("Writes are not allowed outside AllowWrites.");
        }

        BeforeWrite?.Invoke(operation, path);
        ThrowIfUnusable();
        Writes.Add($"{operation} {path}");
    }

    private void RequireFolder(string path)
    {
        if (!_folders.Contains(path))
        {
            throw new DeviceException($"Folder not found: {path}");
        }
    }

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

    private sealed class Scope(FakeStorage owner) : IDisposable
    {
        public void Dispose() => owner.WritesAllowed = false;
    }

    // Returns the first half, then fails like an unplug in the middle of a read.
    private sealed class FailingStream(byte[] content, FakeStorage owner) : MemoryStream(content, writable: false)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (Position >= Length / 2)
            {
                owner.Unplugged = true;
                throw new DeviceException("The device was unplugged during a read.");
            }

            return base.Read(buffer, offset, (int)Math.Min(count, (Length / 2) - Position));
        }

        public override int Read(Span<byte> buffer)
        {
            byte[] temp = new byte[buffer.Length];
            int read = Read(temp, 0, temp.Length);
            temp.AsSpan(0, read).CopyTo(buffer);
            return read;
        }
    }
}
