using TuneDeck.Core.Arrange;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Trash;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// Turns what the user asked for into queue items. The rules are checked here already, against the
/// snapshot, so a refusal shows at once; each operation checks again against the live player.
/// </summary>
public static class TransferPlanner
{
    /// <summary>Most files one drop or "Add files" may queue.</summary>
    public const int MaxFilesPerAdd = 5000;

    /// <summary>Refusal for a dropped path that is neither a file nor a folder.</summary>
    public const string LocalMissing = "This file or folder is no longer on the PC.";

    /// <summary>Refusal for files past <see cref="MaxFilesPerAdd"/>.</summary>
    public const string TooMany = "Too many files at once. Add them in smaller batches.";

    /// <summary>Refusal for a folder edit when the folder holds no song whose tags TuneDeck edits.</summary>
    public const string NoSongsInFolder = "There are no MP3 or WMA songs directly in this folder.";

    /// <summary>Refusal for exporting a folder that holds no files.</summary>
    public const string NothingToExport = "There are no recordings in this folder.";

    private static readonly EnumerationOptions FolderScan = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    /// <summary>
    /// Plans adding files and folders from the PC to a folder. A dropped folder keeps its structure;
    /// its hidden and system files are skipped.
    /// </summary>
    /// <param name="player">The connected player.</param>
    /// <param name="localPaths">Files and folders on the PC.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    public static IReadOnlyList<TransferItem> Add(DeviceSnapshot player, IEnumerable<string> localPaths, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(localPaths);
        List<(string File, string Folder)> files = [];
        List<TransferItem> items = [];
        foreach (string localPath in localPaths)
        {
            string full = Path.GetFullPath(localPath);
            if (File.Exists(full))
            {
                files.Add((full, targetFolder));
            }
            else if (Directory.Exists(full))
            {
                string top = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
                files.AddRange(Directory.EnumerateFiles(full, "*", FolderScan)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .Select(file => (file, FolderFor(targetFolder, top, Path.GetRelativePath(full, Path.GetDirectoryName(file)!)))));
            }
            else
            {
                items.Add(TransferItem.Refusal($"Add {Path.GetFileName(full)}", player.Device.Id, LocalMissing));
            }
        }

        foreach ((string file, string folder) in files.Take(MaxFilesPerAdd))
        {
            string title = $"Add {Path.GetFileName(file)} to {folder}";
            string? problem = folder.Length == 0
                ? TransferRules.InvalidName
                : TransferRules.CheckAdd(player.Capability, Path.GetFileName(file), folder);
            items.Add(problem is null
                ? TransferItem.Planned(title, player.Device.Id, (ops, progress, _) => ops.AddFile(file, folder, progress))
                : TransferItem.Refusal(title, player.Device.Id, problem));
        }

        if (files.Count > MaxFilesPerAdd)
        {
            items.Add(TransferItem.Refusal($"Add {files.Count - MaxFilesPerAdd} more files", player.Device.Id, TooMany));
        }

        return items;
    }

    /// <summary>
    /// Plans adding chosen files with their tags changed first ("Add with tags", Q17). A file without an
    /// edit is added as it is.
    /// </summary>
    /// <param name="player">The connected player.</param>
    /// <param name="files">Files on the PC, each with its tag change or null.</param>
    /// <param name="targetFolder">Folder on the player.</param>
    public static IReadOnlyList<TransferItem> AddWithTags(DeviceSnapshot player, IEnumerable<(string File, TagEdit? Edit)> files, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(files);
        List<TransferItem> items = [];
        foreach ((string file, TagEdit? edit) in files.Take(MaxFilesPerAdd))
        {
            string name = Path.GetFileName(file);
            string title = $"Add {name} to {targetFolder}";
            string? problem = TransferRules.CheckAdd(player.Capability, name, targetFolder)
                ?? (edit is null || TagRules.IsEditableFormat(name) ? null : TagRules.NotEditable);
            items.Add(problem is not null
                ? TransferItem.Refusal(title, player.Device.Id, problem)
                : edit is null
                    ? TransferItem.Planned(title, player.Device.Id, (ops, progress, _) => ops.AddFile(file, targetFolder, progress))
                    : TransferItem.Planned(title + " with new tags", player.Device.Id, (ops, progress, _) => ops.AddFileWithTags(file, targetFolder, edit, progress)));
        }

        return items;
    }

    /// <summary>
    /// Plans a tag change (Q17): for a song, that song; for a folder, every MP3 or WMA song directly inside it,
    /// one queue item each, so one damaged file only skips itself.
    /// </summary>
    /// <param name="player">The connected player.</param>
    /// <param name="node">A song, or a folder.</param>
    /// <param name="edit">The tag change.</param>
    public static IReadOnlyList<TransferItem> EditTags(DeviceSnapshot player, FolderNode node, TagEdit edit)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(edit);
        List<FolderNode> songs = node.IsFolder
            ? node.Children.Where(c => !c.IsFolder && TagRules.IsEditableFormat(c.Name)).ToList()
            : [node];
        if (songs.Count == 0)
        {
            return [TransferItem.Refusal($"Change tags in {node.Path}", player.Device.Id, NoSongsInFolder)];
        }

        return songs
            .Select(song => Plan(
                player,
                $"Change tags of {song.Path}",
                TagRules.CheckOnPlayer(player.Capability, song.Path) ?? TagRules.CheckSize(song.Size),
                (ops, progress, _) => ops.EditTags(song.Path, edit, progress)))
            .ToList();
    }

    /// <summary>
    /// Plans a confirmed tidy-up (Q9): one item per song the user kept ticked, then the emptied folders they
    /// kept ticked, deepest first. Each song is checked again here and again when its turn comes.
    /// </summary>
    /// <param name="player">The connected player.</param>
    /// <param name="changes">The ticked song changes.</param>
    /// <param name="emptyFolders">The ticked folders to remove, from <see cref="TidyPlan.EmptiedFolders"/>.</param>
    public static IReadOnlyList<TransferItem> Tidy(DeviceSnapshot player, IEnumerable<SongChange> changes, IEnumerable<string> emptyFolders)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(emptyFolders);
        List<TransferItem> items = changes
            .Select(change => Plan(
                player,
                TidyTitle(change),
                TidyPlanner.CheckChange(player.Capability, change),
                (ops, progress, _) => ops.Tidy(change, progress)))
            .ToList();
        items.AddRange(emptyFolders.Select(folder => Plan(
            player,
            $"Remove empty folder {folder}",
            TransferRules.CheckExisting(player.Capability, folder),
            (ops, _, _) => ops.RemoveEmptyFolder(folder))));
        return items;
    }

    /// <summary>
    /// Plans copying recordings to a folder on the PC (Q12): a file goes straight into it; a folder is recreated
    /// inside it with its subfolders, one queue item per file, so one failure only skips that file. The player is
    /// only read; names are checked here for a safe PC path (T1) and again when each item runs.
    /// </summary>
    /// <param name="player">The connected player.</param>
    /// <param name="node">A recording, or a folder in the Recordings tab (or the tab's own folder).</param>
    /// <param name="pcFolder">The folder the user chose on the PC.</param>
    public static IReadOnlyList<TransferItem> Export(DeviceSnapshot player, FolderNode node, string pcFolder)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentException.ThrowIfNullOrEmpty(pcFolder);
        List<(FolderNode File, IReadOnlyList<string> Folders)> files = [];
        CollectFiles(node, node.IsFolder ? [node.Name] : [], files);
        if (files.Count == 0)
        {
            return [TransferItem.Refusal($"Export {node.Path} to the PC", player.Device.Id, NothingToExport)];
        }

        bool folderThere = Path.IsPathFullyQualified(pcFolder) && Directory.Exists(pcFolder);
        List<TransferItem> items = files.Take(MaxFilesPerAdd)
            .Select(f => Plan(
                player,
                $"Export {f.File.Path} to the PC",
                TransferRules.CheckExport(player.Capability, f.File.Path)
                    ?? (folderThere ? null : PlayerOperations.PcFolderMissing)
                    ?? ExportPaths.Check(pcFolder, f.Folders, f.File.Name),
                (ops, progress, _) => ops.Export(f.File.Path, pcFolder, f.Folders, progress)))
            .ToList();
        if (files.Count > MaxFilesPerAdd)
        {
            items.Add(TransferItem.Refusal($"Export {files.Count - MaxFilesPerAdd} more files", player.Device.Id, TooMany));
        }

        return items;
    }

    /// <summary>Plans creating a folder.</summary>
    /// <param name="player">The connected player.</param>
    /// <param name="parent">Folder to create it in.</param>
    /// <param name="name">Name of the new folder.</param>
    public static TransferItem NewFolder(DeviceSnapshot player, string parent, string name)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Plan(
            player,
            $"New folder {name} in {parent}",
            TransferRules.CheckNewFolder(player.Capability, parent, name),
            (ops, _, _) => ops.CreateFolder(parent, name));
    }

    /// <summary>Plans deleting a file or folder (to the trash).</summary>
    /// <param name="player">The connected player.</param>
    /// <param name="node">The file or folder.</param>
    public static TransferItem Delete(DeviceSnapshot player, FolderNode node)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(node);
        return Plan(
            player,
            $"Delete {node.Path} (to the trash)",
            TransferRules.CheckExisting(player.Capability, node.Path),
            (ops, progress, cancel) => ops.Delete(node.Path, progress, cancel));
    }

    /// <summary>Plans renaming a file or folder.</summary>
    /// <param name="player">The connected player.</param>
    /// <param name="node">The file or folder.</param>
    /// <param name="newName">The new name.</param>
    public static TransferItem Rename(DeviceSnapshot player, FolderNode node, string newName)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(node);
        return Plan(
            player,
            $"Rename {node.Path} to {newName}",
            TransferRules.CheckRename(player.Capability, node.Path, node.IsFolder, newName),
            (ops, _, _) => ops.Rename(node.Path, newName));
    }

    /// <summary>Plans moving a file or folder to another folder in the same tab.</summary>
    /// <param name="player">The connected player.</param>
    /// <param name="node">The file or folder.</param>
    /// <param name="targetFolder">Folder to move it into.</param>
    public static TransferItem Move(DeviceSnapshot player, FolderNode node, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(node);
        return Plan(
            player,
            $"Move {node.Path} to {targetFolder}",
            TransferRules.CheckMove(player.Capability, node.Path, node.IsFolder, LevelsInside(node), targetFolder),
            (ops, progress, cancel) => ops.Move(node.Path, targetFolder, progress, cancel));
    }

    /// <summary>Plans putting a file from the trash back where it was.</summary>
    /// <param name="player">The connected player.</param>
    /// <param name="entry">The trash entry.</param>
    public static TransferItem Restore(DeviceSnapshot player, TrashEntry entry)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(entry);
        return Plan(
            player,
            $"Restore {entry.OriginalPath}",
            TransferRules.CheckAdd(player.Capability, entry.Name, DevicePath.Parent(entry.OriginalPath)),
            (ops, progress, _) => ops.Restore(entry, progress));
    }

    /// <summary>How many folder levels a folder node contains (0 if it has no subfolders).</summary>
    /// <param name="node">A folder node.</param>
    public static int LevelsInside(FolderNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Children.Where(c => c.IsFolder).Select(c => 1 + LevelsInside(c)).DefaultIfEmpty(0).Max();
    }

    private static void CollectFiles(FolderNode node, IReadOnlyList<string> folders, List<(FolderNode File, IReadOnlyList<string> Folders)> files)
    {
        if (!node.IsFolder)
        {
            files.Add((node, folders));
            return;
        }

        foreach (FolderNode child in node.Children)
        {
            CollectFiles(child, child.IsFolder ? [.. folders, child.Name] : folders, files);
        }
    }

    private static string TidyTitle(SongChange change) =>
        change.Moves || change.Renames
            ? $"Tidy {change.Path} to {change.NewPath}{(change.ChangesTags ? " with new tags" : string.Empty)}"
            : $"Change tags of {change.Path}";

    private static TransferItem Plan(DeviceSnapshot player, string title, string? problem, Action<PlayerOperations, IProgress<double>, CancellationToken> work) =>
        problem is null
            ? TransferItem.Planned(title, player.Device.Id, work)
            : TransferItem.Refusal(title, player.Device.Id, problem);

    // A PC folder name the player can't store makes the whole subfolder unusable: returns "" to refuse.
    private static string FolderFor(string targetFolder, string top, string relative)
    {
        IEnumerable<string> names = new[] { top }.Concat(relative == "." ? [] : relative.Split(Path.DirectorySeparatorChar));
        string folder = DevicePath.Normalize(targetFolder);
        foreach (string name in names)
        {
            if (!DevicePath.IsValidNewName(name))
            {
                return string.Empty;
            }

            folder = DevicePath.Combine(folder, name);
        }

        return folder;
    }
}
