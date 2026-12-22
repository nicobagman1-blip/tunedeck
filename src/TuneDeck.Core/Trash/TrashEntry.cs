namespace TuneDeck.Core.Trash;

/// <summary>A file deleted from the player and kept on the PC (ADR 0004).</summary>
/// <param name="Id">Identifier of the entry; also its folder name in the trash.</param>
/// <param name="OriginalPath">Where the file was on the player.</param>
/// <param name="Size">Size in bytes, verified when the copy was made.</param>
/// <param name="DeletedAt">When it was deleted.</param>
/// <param name="DeviceName">Name of the player it came from.</param>
/// <param name="LocalFile">The copy on the PC.</param>
public sealed record TrashEntry(
    string Id,
    string OriginalPath,
    long Size,
    DateTimeOffset DeletedAt,
    string DeviceName,
    string LocalFile)
{
    /// <summary>File name on the player.</summary>
    public string Name => Devices.DevicePath.Name(OriginalPath);
}
