using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Trash;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// The changes TuneDeck makes to the player (ADR 0004). Each one re-checks the rules against the live
/// device first and throws <see cref="TransferRefusedException"/> before touching anything it may not do.
/// Device failures surface as <see cref="DeviceException"/> and leave nothing half-done that matters:
/// an upload is renamed only once complete and verified, and a file is deleted only after a verified copy
/// exists (in the trash, or at the move's target).
/// </summary>
public sealed class PlayerOperations
{
    /// <summary>Refusal when the file or folder has gone from the player.</summary>
    public const string NotOnPlayer = "It's no longer on the player.";

    /// <summary>Refusal when the target name is taken.</summary>
    public const string NameTaken = "Something with this name is already in that folder.";

    /// <summary>Refusal when the player is too full.</summary>
    public const string NoSpace = "There isn't enough free space on the player.";

    /// <summary>Refusal when the file on the PC can't be read.</summary>
    public const string LocalUnreadable = "The file on the PC can't be opened. It may have been moved or be in use.";

    /// <summary>Refusal for a folder holding entries TuneDeck can't handle safely.</summary>
    public const string UnsafeContents = "This folder holds files TuneDeck can't handle safely, so it is left as it is.";

    /// <summary>Refusal for a trash copy that does not match its record.</summary>
    public const string TrashDamaged = "The copy in the trash is missing or damaged.";

    private readonly IDeviceStorage _storage;
    private readonly DeviceCapability _capability;
    private readonly TrashStore _trash;
    private readonly string _staging;
    private readonly IAppLog _log;

    /// <summary>Creates the operations for one opened player.</summary>
    /// <param name="storage">The opened storage.</param>
    /// <param name="capability">The player's capability.</param>
    /// <param name="trash">Where deleted files go.</param>
    /// <param name="stagingFolder">Local folder for copies in transit during a move; created when needed.</param>
    /// <param name="log">Where changes are recorded (device paths and file names only, T6).</param>
    public PlayerOperations(IDeviceStorage storage, DeviceCapability capability, TrashStore trash, string stagingFolder, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(trash);
        ArgumentException.ThrowIfNullOrEmpty(stagingFolder);
        ArgumentNullException.ThrowIfNull(log);
        _storage = storage;
        _capability = capability;
        _trash = trash;
        _staging = stagingFolder;
        _log = log;
    }

    /// <summary>Adds a file from the PC to a folder, creating missing folders below the content folder.</summary>
    /// <param name="localPath">The file on the PC.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    /// <param name="progress">Receives the fraction copied.</param>
    public void AddFile(string localPath, string targetFolder, IProgress<double>? progress)
    {
        string name = Path.GetFileName(localPath);
        Refuse(TransferRules.CheckAdd(_capability, name, targetFolder));
        using FileStream source = OpenLocal(localPath);
        using (_storage.AllowWrites())
        {
            string folder = EnsureFolder(targetFolder);
            Upload(source, folder, name, progress);
        }

        _log.Info($"Added '{name}' to '{targetFolder}' ({source.Length} bytes).");
    }

    /// <summary>Creates a folder.</summary>
    /// <param name="parent">Folder to create it in.</param>
    /// <param name="name">Name of the new folder.</param>
    public void CreateFolder(string parent, string name)
    {
        Refuse(TransferRules.CheckNewFolder(_capability, parent, name));
        using (_storage.AllowWrites())
        {
            if (Find(parent) is not { IsFolder: true })
            {
                throw new TransferRefusedException(NotOnPlayer);
            }

            RequireFree(parent, name);
            _storage.CreateFolder(DevicePath.Combine(parent, name));
        }

        _log.Info($"Created folder '{DevicePath.Combine(parent, name)}'.");
    }

    /// <summary>Deletes a file or folder; every file goes to the trash first.</summary>
    /// <param name="path">File or folder on the player.</param>
    /// <param name="progress">Receives the fraction done.</param>
    /// <param name="cancel">Checked between files of a folder.</param>
    public void Delete(string path, IProgress<double>? progress, CancellationToken cancel)
    {
        Refuse(TransferRules.CheckExisting(_capability, path));
        using (_storage.AllowWrites())
        {
            DeviceEntry entry = Find(path) ?? throw new TransferRefusedException(NotOnPlayer);
            if (!entry.IsFolder)
            {
                _trash.MoveToTrash(_storage, path, entry.Size);
                progress?.Report(1);
                return;
            }

            FolderContents contents = ReadFolder(path);
            long total = Math.Max(1, contents.Files.Sum(f => f.Size));
            long done = 0;
            foreach ((string file, long size) in contents.Files)
            {
                cancel.ThrowIfCancellationRequested();
                _trash.MoveToTrash(_storage, file, size);
                done += size;
                progress?.Report((double)done / total);
            }

            RemoveFolders(contents);
            _log.Info($"Deleted folder '{path}' ({contents.Files.Count} files to the trash).");
        }
    }

    /// <summary>Renames a file or folder in place.</summary>
    /// <param name="path">File or folder on the player.</param>
    /// <param name="newName">The new name.</param>
    public void Rename(string path, string newName)
    {
        Refuse(TransferRules.CheckExisting(_capability, path));
        using (_storage.AllowWrites())
        {
            DeviceEntry entry = Find(path) ?? throw new TransferRefusedException(NotOnPlayer);
            Refuse(TransferRules.CheckRename(_capability, path, entry.IsFolder, newName));
            bool caseOnly = string.Equals(entry.Name, newName, StringComparison.OrdinalIgnoreCase);
            if (string.Equals(entry.Name, newName, StringComparison.Ordinal))
            {
                return;
            }

            if (!caseOnly)
            {
                RequireFree(DevicePath.Parent(path), newName);
            }

            _storage.Rename(path, newName);
        }

        _log.Info($"Renamed '{path}' to '{newName}'.");
    }

    /// <summary>
    /// Moves a file or folder to another folder in the same tab. The player cannot move files, so each
    /// file is copied to the PC, uploaded to the target, verified, and only then deleted at its old place.
    /// </summary>
    /// <param name="path">File or folder on the player.</param>
    /// <param name="targetFolder">Folder to move it into.</param>
    /// <param name="progress">Receives the fraction done.</param>
    /// <param name="cancel">Checked between files of a folder.</param>
    public void Move(string path, string targetFolder, IProgress<double>? progress, CancellationToken cancel)
    {
        Refuse(TransferRules.CheckExisting(_capability, path));
        using (_storage.AllowWrites())
        {
            DeviceEntry entry = Find(path) ?? throw new TransferRefusedException(NotOnPlayer);
            FolderContents? contents = entry.IsFolder ? ReadFolder(path) : null;
            Refuse(TransferRules.CheckMove(_capability, path, entry.IsFolder, contents?.LevelsInside ?? 0, targetFolder));
            if (Find(targetFolder) is not { IsFolder: true })
            {
                throw new TransferRefusedException(NotOnPlayer);
            }

            RequireFree(targetFolder, entry.Name);
            if (contents is null)
            {
                MoveFile(path, entry.Size, targetFolder, progress);
            }
            else
            {
                MoveFolder(path, contents, targetFolder, progress, cancel);
            }
        }

        _log.Info($"Moved '{path}' to '{targetFolder}'.");
    }

    /// <summary>Puts a file from the trash back where it was, recreating missing folders.</summary>
    /// <param name="entry">The trash entry.</param>
    /// <param name="progress">Receives the fraction copied.</param>
    public void Restore(TrashEntry entry, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string folder = DevicePath.Parent(entry.OriginalPath);
        Refuse(TransferRules.CheckAdd(_capability, entry.Name, folder));
        using (FileStream source = OpenLocal(entry.LocalFile))
        {
            if (source.Length != entry.Size)
            {
                throw new TransferRefusedException(TrashDamaged);
            }

            using (_storage.AllowWrites())
            {
                Upload(source, EnsureFolder(folder), entry.Name, progress);
            }
        }

        _trash.Remove(entry);
        _log.Info($"Restored '{entry.OriginalPath}' from the trash.");
    }

    private static void Refuse(string? reason)
    {
        if (reason is not null)
        {
            throw new TransferRefusedException(reason);
        }
    }

    private static FileStream OpenLocal(string localPath)
    {
        try
        {
            return new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new TransferRefusedException(LocalUnreadable, ex);
        }
    }

    // Upload under a temporary name, check the size the player reports, then give it its real name (T5).
    private void Upload(Stream source, string folder, string name, IProgress<double>? progress)
    {
        RequireFree(folder, name);
        if (_storage.GetSpace().FreeBytes < source.Length)
        {
            throw new TransferRefusedException(NoSpace);
        }

        string temp = DevicePath.Combine(folder, PartialFiles.TempName(name));
        if (Find(temp) is not null)
        {
            _storage.DeleteFile(temp);
        }

        try
        {
            using var counted = new ProgressStream(source, progress);
            _storage.Upload(counted, temp);
            DeviceEntry uploaded = Find(temp) ?? throw new DeviceException($"Upload of '{temp}' is missing afterwards.");
            if (uploaded.Size != source.Length)
            {
                throw new DeviceException($"Upload of '{temp}' has {uploaded.Size} bytes; expected {source.Length}.");
            }
        }
        catch (DeviceException)
        {
            TryDelete(temp);
            throw;
        }

        _storage.Rename(temp, name);
    }

    private void TryDelete(string path)
    {
        try
        {
            if (Find(path) is not null)
            {
                _storage.DeleteFile(path);
            }
        }
        catch (DeviceException ex)
        {
            // Probably unplugged; the partial file is removed on the next connect.
            _log.Failure($"Could not remove unfinished upload '{path}' now.", ex);
        }
    }

    private void MoveFile(string path, long size, string targetFolder, IProgress<double>? progress)
    {
        string folder = Path.Combine(_staging, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string copy = LocalPaths.Combine(folder, DevicePath.Name(path));
            DeviceDownload.ToFile(_storage, path, copy, size);
            using (var source = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Upload(source, targetFolder, DevicePath.Name(path), progress);
            }

            _storage.DeleteFile(path);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private void MoveFolder(string path, FolderContents contents, string targetFolder, IProgress<double>? progress, CancellationToken cancel)
    {
        string newRoot = DevicePath.Combine(targetFolder, DevicePath.Name(path));
        foreach (string folder in contents.Folders.AsEnumerable().Reverse())
        {
            _storage.CreateFolder(Rebase(folder, path, newRoot));
        }

        long total = Math.Max(1, contents.Files.Sum(f => f.Size));
        long done = 0;
        foreach ((string file, long size) in contents.Files)
        {
            cancel.ThrowIfCancellationRequested();
            MoveFile(file, size, DevicePath.Parent(Rebase(file, path, newRoot)), null);
            done += size;
            progress?.Report((double)done / total);
        }

        RemoveFolders(contents);
    }

    private static string Rebase(string path, string oldRoot, string newRoot) =>
        DevicePath.Normalize(newRoot + "\\" + string.Join('\\', DevicePath.Segments(path).Skip(DevicePath.Segments(oldRoot).Count)));

    // Partial uploads inside are deleted directly: they are incomplete copies of files on the PC.
    private void RemoveFolders(FolderContents contents)
    {
        foreach (string partial in contents.Partials)
        {
            _storage.DeleteFile(partial);
        }

        foreach (string folder in contents.Folders)
        {
            _storage.DeleteFolder(folder);
        }
    }

    // Walks from the root using the player's own spelling of each folder; creates missing folders,
    // but only below the content folder.
    private string EnsureFolder(string folder)
    {
        string area = TransferRules.AreaOf(_capability, folder) ?? throw new TransferRefusedException(TransferRules.OutsideAreas);
        int areaLevels = DevicePath.Segments(area).Count;
        string current = DevicePath.Root;
        int level = 0;
        foreach (string segment in DevicePath.Segments(folder))
        {
            DeviceEntry? existing = _storage.ListFolder(current)
                .FirstOrDefault(e => string.Equals(e.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (existing is { IsFolder: false })
            {
                throw new TransferRefusedException(NameTaken);
            }

            if (existing is null)
            {
                if (level < areaLevels)
                {
                    throw new TransferRefusedException(NotOnPlayer);
                }

                Refuse(TransferRules.CheckNewFolder(_capability, current, segment));
                _storage.CreateFolder(DevicePath.Combine(current, segment));
                _log.Info($"Created folder '{DevicePath.Combine(current, segment)}'.");
            }

            current = DevicePath.Combine(current, existing?.Name ?? segment);
            level++;
        }

        return current;
    }

    private void RequireFree(string folder, string name)
    {
        if (_storage.ListFolder(folder).Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new TransferRefusedException(NameTaken);
        }
    }

    // Looks a path up from the root, so a folder that has gone is reported as missing, not as a device failure.
    private DeviceEntry? Find(string path)
    {
        DeviceEntry current = new(DevicePath.Root, IsFolder: true, Size: 0);
        string folder = DevicePath.Root;
        foreach (string segment in DevicePath.Segments(path))
        {
            if (!current.IsFolder)
            {
                return null;
            }

            DeviceEntry? next = _storage.ListFolder(folder)
                .FirstOrDefault(e => string.Equals(e.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (next is null)
            {
                return null;
            }

            current = next;
            folder = DevicePath.Combine(folder, next.Name);
        }

        return current;
    }

    // Everything below a folder, refusing the whole folder if anything in it is not safe to touch.
    private FolderContents ReadFolder(string path)
    {
        var contents = new FolderContents();
        Walk(path, 0);
        contents.Folders.Add(DevicePath.Normalize(path));
        return contents;

        void Walk(string folder, int depth)
        {
            if (depth >= DeviceBrowser.MaxTreeDepth)
            {
                throw new TransferRefusedException(UnsafeContents);
            }

            contents.LevelsInside = Math.Max(contents.LevelsInside, depth);
            foreach (DeviceEntry entry in _storage.ListFolder(folder))
            {
                if (!DevicePath.IsSafeName(entry.Name) || ProtectedFiles.IsProtected(folder, entry.Name))
                {
                    throw new TransferRefusedException(UnsafeContents);
                }

                string child = DevicePath.Combine(folder, entry.Name);
                if (entry.IsFolder)
                {
                    Walk(child, depth + 1);
                    contents.Folders.Add(child);
                }
                else if (PartialFiles.IsPartial(entry.Name))
                {
                    contents.Partials.Add(child);
                }
                else
                {
                    contents.Files.Add((child, entry.Size));
                }
            }
        }
    }

    // Folders are listed deepest first, so they can be removed in order once emptied.
    private sealed class FolderContents
    {
        public List<(string Path, long Size)> Files { get; } = [];

        public List<string> Partials { get; } = [];

        public List<string> Folders { get; } = [];

        public int LevelsInside { get; set; }
    }
}
