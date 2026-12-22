using System.Globalization;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// The checks every change passes before it touches the player (Q10, Q12, ADR 0004). Each returns
/// null if the change is allowed, or a fixed reason for the user. Anything not known to be safe is refused.
/// </summary>
public static class TransferRules
{
    /// <summary>Refusal for paths outside the three content folders or for a content folder itself.</summary>
    public const string OutsideAreas = "TuneDeck only changes files inside the Music, Audiobooks and Recordings folders.";

    /// <summary>Refusal for the player's system files.</summary>
    public const string ProtectedFile = "This is one of the player's system files. TuneDeck never changes it.";

    /// <summary>Refusal for adding to the recordings folder.</summary>
    public const string AddOnlyToMusic = "Files can be added to Music and Audiobooks only.";

    /// <summary>Refusal for a name the player cannot store.</summary>
    public const string InvalidName = "This name can't be used on the player. Avoid \\ / : * ? \" < > | and a dot or space at the end.";

    /// <summary>Refusal for a rename that changes a file's type.</summary>
    public const string ExtensionChanged = "Keep the file's extension, or the player may no longer play it.";

    /// <summary>Refusal for moving between tabs.</summary>
    public const string OtherArea = "Files can only be moved within the same tab.";

    /// <summary>Refusal for moving a folder into itself.</summary>
    public const string IntoItself = "A folder can't be moved into itself.";

    /// <summary>Refusal for moving to the folder something is already in.</summary>
    public const string SameFolder = "It's already in that folder.";

    /// <summary>Refusal for exporting anything but a recording.</summary>
    public const string ExportOnlyRecordings = "Only recordings can be exported to the PC.";

    /// <summary>The content folders, as normalised paths, with whether files may be added to them.</summary>
    /// <param name="capability">The player's capability.</param>
    public static IReadOnlyList<(string Path, bool AllowsAdding)> Areas(DeviceCapability capability)
    {
        ArgumentNullException.ThrowIfNull(capability);
        return ContentArea.All(capability)
            .Select(area => (DevicePath.Normalize(area.Path), !DevicePath.AreSame(area.Path, ContentArea.RecordingsPath)))
            .ToList();
    }

    /// <summary>The content folder a path lies in (or is), or null.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="path">Any device path.</param>
    public static string? AreaOf(DeviceCapability capability, string path) =>
        Areas(capability).Select(a => a.Path).FirstOrDefault(area => DevicePath.IsSameOrInside(path, area));

    /// <summary>Folder levels between the content folder and <paramref name="folder"/>: 0 for the content folder itself.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="folder">A folder inside a content folder.</param>
    public static int Level(DeviceCapability capability, string folder)
    {
        string area = AreaOf(capability, folder) ?? throw new ArgumentException("Not inside a content folder.", nameof(folder));
        return DevicePath.Segments(folder).Count - DevicePath.Segments(area).Count;
    }

    /// <summary>Checks an existing file or folder may be changed (deleted, renamed, moved).</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="path">Path of the file or folder.</param>
    public static string? CheckExisting(DeviceCapability capability, string path)
    {
        if (!DevicePath.IsSafePath(path) || DevicePath.Segments(path).Count == 0)
        {
            return OutsideAreas;
        }

        if (ProtectedFiles.IsProtected(DevicePath.Parent(path), DevicePath.Name(path)))
        {
            return ProtectedFile;
        }

        string? area = AreaOf(capability, path);
        return area is null || DevicePath.AreSame(area, path) ? OutsideAreas : null;
    }

    /// <summary>Checks a file on the player may be copied to the PC (Q12: recordings only). The player is only read.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="path">Path of the file.</param>
    public static string? CheckExport(DeviceCapability capability, string path) =>
        CheckExisting(capability, path)
            ?? (DevicePath.IsSameOrInside(path, ContentArea.RecordingsPath) ? null : ExportOnlyRecordings);

    /// <summary>Checks a file from the PC may be added to a folder (Q10: refuse what the player can't play).</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="fileName">Name of the file to add.</param>
    /// <param name="targetFolder">Folder it goes to; it or its missing parents are created.</param>
    public static string? CheckAdd(DeviceCapability capability, string fileName, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(capability);
        if (CheckTargetFolder(capability, targetFolder) is { } folderProblem)
        {
            return folderProblem;
        }

        if (!DevicePath.IsValidNewName(fileName) || PartialFiles.IsPartial(fileName))
        {
            return InvalidName;
        }

        return CheckFormat(capability, fileName) ?? CheckDepth(capability, Level(capability, targetFolder));
    }

    /// <summary>Checks a new folder may be created.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="parent">Folder to create it in.</param>
    /// <param name="name">Name of the new folder.</param>
    public static string? CheckNewFolder(DeviceCapability capability, string parent, string name)
    {
        if (CheckTargetFolder(capability, parent) is { } folderProblem)
        {
            return folderProblem;
        }

        return DevicePath.IsValidNewName(name) ? CheckDepth(capability, Level(capability, parent) + 1) : InvalidName;
    }

    /// <summary>Checks a file or folder may be renamed.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="path">Path of the file or folder.</param>
    /// <param name="isFolder">True for a folder.</param>
    /// <param name="newName">The new name.</param>
    public static string? CheckRename(DeviceCapability capability, string path, bool isFolder, string newName)
    {
        if (CheckExisting(capability, path) is { } problem)
        {
            return problem;
        }

        if (!DevicePath.IsValidNewName(newName) || PartialFiles.IsPartial(newName))
        {
            return InvalidName;
        }

        bool sameExtension = string.Equals(Path.GetExtension(newName), Path.GetExtension(DevicePath.Name(path)), StringComparison.OrdinalIgnoreCase);
        return isFolder || sameExtension ? null : ExtensionChanged;
    }

    /// <summary>Checks a file or folder may be moved to another folder in the same tab.</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="path">Path of the file or folder.</param>
    /// <param name="isFolder">True for a folder.</param>
    /// <param name="levelsInside">For a folder, how many folder levels it contains (0 if none).</param>
    /// <param name="targetFolder">Folder to move it into.</param>
    public static string? CheckMove(DeviceCapability capability, string path, bool isFolder, int levelsInside, string targetFolder)
    {
        if (CheckExisting(capability, path) is { } problem)
        {
            return problem;
        }

        if (!DevicePath.IsSafePath(targetFolder) || AreaOf(capability, targetFolder) is not { } targetArea)
        {
            return OutsideAreas;
        }

        if (!DevicePath.AreSame(targetArea, AreaOf(capability, path)!))
        {
            return OtherArea;
        }

        if (isFolder && DevicePath.IsSameOrInside(targetFolder, path))
        {
            return IntoItself;
        }

        if (DevicePath.AreSame(DevicePath.Parent(path), targetFolder))
        {
            return SameFolder;
        }

        int level = Level(capability, targetFolder) + (isFolder ? 1 + levelsInside : 0);
        return CheckDepth(capability, level);
    }

    private static string? CheckTargetFolder(DeviceCapability capability, string folder)
    {
        if (!DevicePath.IsSafePath(folder))
        {
            return OutsideAreas;
        }

        return Areas(capability).FirstOrDefault(a => DevicePath.IsSameOrInside(folder, a.Path)) switch
        {
            (null, _) => OutsideAreas,
            (_, false) => AddOnlyToMusic,
            _ => null,
        };
    }

    /// <summary>Checks the player can play a file, by its extension (Q10).</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="fileName">File name.</param>
    public static string? CheckFormat(DeviceCapability capability, string fileName)
    {
        ArgumentNullException.ThrowIfNull(capability);
        string extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (capability.Formats.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        string plays = string.Join(", ", capability.Formats.Select(f => f.ToUpperInvariant()));
        return extension.Length == 0
            ? $"This file has no extension. The player plays {plays}."
            : $"The player can't play .{extension} files. It plays {plays}.";
    }

    private static string? CheckDepth(DeviceCapability capability, int level) =>
        level <= capability.MaxDepth
            ? null
            : string.Format(
                CultureInfo.InvariantCulture,
                "This would be {0} folders deep. The player only reads {1} folder levels inside its content folders.",
                level,
                capability.MaxDepth);
}
