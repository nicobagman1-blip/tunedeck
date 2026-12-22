using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Trash;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// The changes TuneDeck makes to the player (ADR 0004), and reading a song's tags. Each one re-checks the
/// rules against the live device first and throws <see cref="TransferRefusedException"/> before touching
/// anything it may not do. Device failures surface as <see cref="DeviceException"/> and leave nothing
/// half-done that matters: an upload is renamed only once complete and verified, and a file is deleted only
/// after a verified copy exists (in the trash, or at the move's target). Copies in transit and tag edits
/// live in a staging folder on the PC; the user's own files are only ever read (ADR 0007).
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

    /// <summary>Refusal for removing a folder that holds files again.</summary>
    public const string NotEmpty = "This folder isn't empty, so it is left as it is.";

    /// <summary>Refusal when the folder chosen on the PC has gone.</summary>
    public const string PcFolderMissing = "The folder on the PC can't be found. Choose it again.";

    /// <summary>Refusal when the PC's drive is too full for an export.</summary>
    public const string PcNoSpace = "There isn't enough free space on the PC for this file.";

    /// <summary>Refusal when the export can't be written on the PC.</summary>
    public const string PcWriteFailed = "The file couldn't be saved in the folder on the PC. Check that the folder can be written to.";

    /// <summary>Refusal when every numbered name is taken on the PC.</summary>
    public const string PcNamesTaken = "Too many files with this name are already in the folder on the PC.";

    // Rough shares of a tag edit's time, for progress: download, upload, copy to the trash; then the rename.
    private const double DownloadShare = 0.3;
    private const double UploadShare = 0.7;
    private const double TrashShare = 0.95;

    private readonly IDeviceStorage _storage;
    private readonly DeviceCapability _capability;
    private readonly TrashStore _trash;
    private readonly string _staging;
    private readonly ITagFiles _tags;
    private readonly IAppLog _log;

    /// <summary>Creates the operations for one opened player.</summary>
    /// <param name="storage">The opened storage.</param>
    /// <param name="capability">The player's capability.</param>
    /// <param name="trash">Where deleted files go.</param>
    /// <param name="stagingFolder">Local folder for copies in transit (moves, tag edits); created when needed.</param>
    /// <param name="tags">Reads and writes tags of local copies.</param>
    /// <param name="log">Where changes are recorded (device paths and file names only, never tag contents, T6).</param>
    public PlayerOperations(IDeviceStorage storage, DeviceCapability capability, TrashStore trash, string stagingFolder, ITagFiles tags, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(trash);
        ArgumentException.ThrowIfNullOrEmpty(stagingFolder);
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(log);
        _storage = storage;
        _capability = capability;
        _trash = trash;
        _staging = stagingFolder;
        _tags = tags;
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
        AddLocal(localPath, name, targetFolder, progress);
    }

    /// <summary>
    /// Adds a file from the PC with changed tags (Q8). The tags are written to a staging copy, which is
    /// uploaded; the file on the PC is only read.
    /// </summary>
    /// <param name="localPath">The file on the PC.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    /// <param name="edit">The tag change.</param>
    /// <param name="progress">Receives the fraction copied.</param>
    public void AddFileWithTags(string localPath, string targetFolder, TagEdit edit, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(edit);
        string name = Path.GetFileName(localPath);
        Refuse(TransferRules.CheckAdd(_capability, name, targetFolder));
        Refuse(TagRules.IsEditableFormat(name) ? null : TagRules.NotEditable);
        using StagingFolder staging = StagingFolder.Create(_staging, _log);
        string copy = staging.FileFor(name);
        using (FileStream source = OpenLocal(localPath))
        {
            Refuse(TagRules.CheckSize(source.Length));
            using var target = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            source.CopyTo(target);
        }

        bool changed = ApplyTags(copy, name, edit);
        AddLocal(copy, name, targetFolder, progress);
        _log.Info(changed ? $"Tags of '{name}' were changed before adding." : $"Tags of '{name}' were already as asked.");
    }

    /// <summary>Reads the tags of a song on the player from a staging copy.</summary>
    /// <param name="path">The song on the player.</param>
    /// <returns>The tags, cleaned and capped (T3).</returns>
    public SongTags ReadTags(string path)
    {
        Refuse(TagRules.CheckOnPlayer(_capability, path));
        DeviceEntry entry = FindSong(path);
        using StagingFolder staging = StagingFolder.Create(_staging, _log);
        string copy = staging.FileFor(entry.Name);
        DeviceDownload.ToFile(_storage, path, copy, entry.Size);
        return ReadTagFile(copy, entry.Name);
    }

    /// <summary>
    /// Changes the tags of a song on the player (Q8). MTP can't change a file in place, so: copy it to
    /// staging, write the tags there, upload under the temporary name, verify the size, move the old copy to
    /// the trash, and only then give the new copy the song's name. Whatever step fails, the song stays
    /// playable on the player or restorable from the trash; a temporary copy left behind is removed on the
    /// next connect (ADR 0007).
    /// </summary>
    /// <param name="path">The song on the player.</param>
    /// <param name="edit">The tag change.</param>
    /// <param name="progress">Receives the fraction done.</param>
    /// <returns>False if the tags were already as asked, so nothing was changed.</returns>
    public bool EditTags(string path, TagEdit edit, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(edit);
        Refuse(TagRules.CheckOnPlayer(_capability, path));
        using StagingFolder staging = StagingFolder.Create(_staging, _log);
        using (_storage.AllowWrites())
        {
            DeviceEntry entry = FindSong(path);
            string copy = staging.FileFor(entry.Name);
            DeviceDownload.ToFile(_storage, path, copy, entry.Size);
            progress?.Report(DownloadShare);
            if (!ApplyTags(copy, entry.Name, edit))
            {
                _log.Info($"Tags of '{path}' were already as asked; nothing changed.");
                return false;
            }

            string folder = DevicePath.Parent(path);
            string temp;
            using (var source = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                temp = UploadToTemp(source, folder, entry.Name, new PartProgress(progress, DownloadShare, UploadShare));
            }

            try
            {
                _trash.MoveToTrash(_storage, path, entry.Size);
            }
            catch
            {
                TryDelete(temp);
                throw;
            }

            progress?.Report(TrashShare);
            _storage.Rename(temp, entry.Name);
        }

        _log.Info($"Changed the tags of '{path}'; the old copy is in the trash.");
        return true;
    }

    /// <summary>
    /// Copies a recording to the PC (Q12). The player is only read. The PC path is built from sanitised device
    /// names and stays inside <paramref name="pcRoot"/> (T1); a taken name gets a number, so nothing on the PC
    /// is overwritten; the copy's size is checked, and an unfinished copy is removed.
    /// </summary>
    /// <param name="path">The recording on the player.</param>
    /// <param name="pcRoot">The folder the user chose on the PC.</param>
    /// <param name="deviceFolders">Device folder names to recreate below it, outermost first.</param>
    /// <param name="progress">Receives the fraction copied.</param>
    /// <returns>The file written on the PC.</returns>
    public string Export(string path, string pcRoot, IReadOnlyList<string> deviceFolders, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(deviceFolders);
        Refuse(TransferRules.CheckExport(_capability, path));
        if (!Path.IsPathFullyQualified(pcRoot) || !Directory.Exists(pcRoot))
        {
            throw new TransferRefusedException(PcFolderMissing);
        }

        Refuse(ExportPaths.Check(pcRoot, deviceFolders, DevicePath.Name(path)));
        DeviceEntry entry = Find(path) is { IsFolder: false } found ? found : throw new TransferRefusedException(NotOnPlayer);
        string folder = ExportPaths.FolderFor(pcRoot, deviceFolders);
        try
        {
            Directory.CreateDirectory(folder);
            Refuse(HasPcSpace(folder, entry.Size) ? null : PcNoSpace);
            foreach (string candidate in ExportPaths.Candidates(entry.Name))
            {
                string local = LocalPaths.Combine(folder, candidate);
                FileStream target;
                try
                {
                    target = new FileStream(local, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && (File.Exists(local) || Directory.Exists(local)))
                {
                    continue;
                }

                DeviceDownload.Into(_storage, path, target, entry.Size, progress);
                _log.Info($"Exported '{path}' to the PC as '{candidate}' ({entry.Size} bytes).");
                return local;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // PC paths stay out of the log (T6): the exception message may hold one.
            _log.Info($"Exporting '{path}' failed on the PC side ({ex.GetType().Name}).");
            throw new TransferRefusedException(PcWriteFailed, ex);
        }

        throw new TransferRefusedException(PcNamesTaken);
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

    /// <summary>
    /// Applies one song's tidy-up change (Q9): a new place or name, new tags, or both, in one pass. A rename
    /// alone is done in place. Otherwise the song is copied to staging, its tags are written there, the copy is
    /// uploaded under the temporary name and verified; when the new name differs from the old one it gets its
    /// name before the old copy goes (to the trash if the tags changed, else deleted, as in a move), so at
    /// every step the song is playable at its old place, its new one, or both. When the name stays the same,
    /// the old copy goes to the trash first, as in a tag edit (ADR 0007). Nothing is ever overwritten.
    /// </summary>
    /// <param name="change">The planned change.</param>
    /// <param name="progress">Receives the fraction done.</param>
    public void Tidy(SongChange change, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(change);
        string folder = DevicePath.Parent(change.NewPath);
        string name = DevicePath.Name(change.NewPath);
        TagEdit? edit = change.Edit;
        Refuse(TidyPlanner.CheckChange(_capability, change));
        if (edit is null && !change.Moves)
        {
            Rename(change.Path, name);
            return;
        }

        using StagingFolder staging = StagingFolder.Create(_staging, _log);
        using (_storage.AllowWrites())
        {
            DeviceEntry entry = FindSong(change.Path);
            string target = EnsureFolder(folder);
            bool sameName = !change.Moves && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase);
            if (!sameName)
            {
                RequireFree(target, name);
            }

            string copy = staging.FileFor(entry.Name);
            DeviceDownload.ToFile(_storage, change.Path, copy, entry.Size);
            progress?.Report(DownloadShare);
            bool tagsChanged = edit is not null && ApplyTags(copy, entry.Name, edit);
            if (!tagsChanged && !change.Moves)
            {
                RenameInPlace(change.Path, entry.Name, name);
                return;
            }

            string temp;
            using (var source = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                temp = UploadToTemp(source, target, name, new PartProgress(progress, DownloadShare, UploadShare));
            }

            if (sameName)
            {
                ReplaceInPlace(change.Path, entry, temp, name);
            }
            else
            {
                _storage.Rename(temp, name);
                progress?.Report(TrashShare);
                RemoveOriginal(change.Path, entry.Size, tagsChanged);
            }
        }

        _log.Info($"Tidied '{change.Path}' to '{change.NewPath}'{(edit is null ? string.Empty : " with new tags")}.");
    }

    /// <summary>Removes a folder emptied by a tidy-up; refused, and left alone, if it holds any file now.</summary>
    /// <param name="path">The folder.</param>
    public void RemoveEmptyFolder(string path)
    {
        Refuse(TransferRules.CheckExisting(_capability, path));
        using (_storage.AllowWrites())
        {
            if (Find(path) is not { IsFolder: true })
            {
                throw new TransferRefusedException(NotOnPlayer);
            }

            FolderContents contents = ReadFolder(path);
            if (contents.Files.Count > 0)
            {
                throw new TransferRefusedException(NotEmpty);
            }

            RemoveFolders(contents);
        }

        _log.Info($"Removed empty folder '{path}'.");
    }

    // Tags were already as asked and the song stays in its folder: at most a rename is left.
    private void RenameInPlace(string path, string oldName, string newName)
    {
        if (!string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            _storage.Rename(path, newName);
        }
    }

    // Same folder, same name: the old copy must go before the new one can take its name (ADR 0007 order).
    private void ReplaceInPlace(string path, DeviceEntry entry, string temp, string name)
    {
        try
        {
            _trash.MoveToTrash(_storage, path, entry.Size);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        _storage.Rename(temp, name);
    }

    // The verified copy already has its name; the old one goes to the trash if its tags differ, else as in a move.
    private void RemoveOriginal(string path, long size, bool tagsChanged)
    {
        if (tagsChanged)
        {
            _trash.MoveToTrash(_storage, path, size);
        }
        else
        {
            _storage.DeleteFile(path);
        }
    }

    private static void Refuse(string? reason)
    {
        if (reason is not null)
        {
            throw new TransferRefusedException(reason);
        }
    }

    // Free space on the PC drive; true when it can't be read (a network folder), as the copy then fails cleanly.
    private static bool HasPcSpace(string folder, long size)
    {
        try
        {
            string? root = Path.GetPathRoot(folder);
            return string.IsNullOrEmpty(root) || new DriveInfo(root).AvailableFreeSpace >= size;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return true;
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

    private void AddLocal(string sourcePath, string name, string targetFolder, IProgress<double>? progress)
    {
        using FileStream source = OpenLocal(sourcePath);
        using (_storage.AllowWrites())
        {
            string folder = EnsureFolder(targetFolder);
            Upload(source, folder, name, progress);
        }

        _log.Info($"Added '{name}' to '{targetFolder}' ({source.Length} bytes).");
    }

    // The song as the player lists it now; refused if it has gone, is a folder, or is too large to parse (T3).
    private DeviceEntry FindSong(string path)
    {
        DeviceEntry entry = Find(path) is { IsFolder: false } found ? found : throw new TransferRefusedException(NotOnPlayer);
        Refuse(TagRules.CheckSize(entry.Size));
        return entry;
    }

    private SongTags ReadTagFile(string copy, string name)
    {
        try
        {
            return TagRules.Clean(_tags.Read(copy));
        }
        catch (TagException ex)
        {
            _log.Failure($"Tags of '{name}' could not be read.", ex);
            throw new TransferRefusedException(TagRules.Unreadable, ex);
        }
    }

    // Writes the edit to a staging copy; false if the tags already match it.
    private bool ApplyTags(string copy, string name, TagEdit edit)
    {
        SongTags current = ReadTagFile(copy, name);
        SongTags wanted = edit.ApplyTo(current);
        if (wanted == current)
        {
            return false;
        }

        File.SetAttributes(copy, File.GetAttributes(copy) & ~FileAttributes.ReadOnly);
        try
        {
            _tags.Write(copy, wanted);
        }
        catch (TagException ex)
        {
            _log.Failure($"Tags of '{name}' could not be written.", ex);
            throw new TransferRefusedException(TagRules.Unreadable, ex);
        }

        return true;
    }

    // Upload under a temporary name, check the size the player reports, then give it its real name (T5).
    private void Upload(Stream source, string folder, string name, IProgress<double>? progress)
    {
        RequireFree(folder, name);
        string temp = UploadToTemp(source, folder, name, progress);
        _storage.Rename(temp, name);
    }

    // The upload itself: on any device failure the unfinished copy is removed (or left for the next connect).
    private string UploadToTemp(Stream source, string folder, string name, IProgress<double>? progress)
    {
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

        return temp;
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
        using StagingFolder staging = StagingFolder.Create(_staging, _log);
        string copy = staging.FileFor(DevicePath.Name(path));
        DeviceDownload.ToFile(_storage, path, copy, size);
        using (var source = new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Upload(source, targetFolder, DevicePath.Name(path), progress);
        }

        _storage.DeleteFile(path);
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

    // Maps an upload's 0..1 onto part of a longer operation's progress.
    private sealed class PartProgress(IProgress<double>? outer, double from, double to) : IProgress<double>
    {
        public void Report(double value) => outer?.Report(from + ((to - from) * value));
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
