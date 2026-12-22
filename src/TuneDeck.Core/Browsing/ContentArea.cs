using TuneDeck.Core.Capabilities;

namespace TuneDeck.Core.Browsing;

/// <summary>One of the player's content areas, shown as a tab (Q12).</summary>
/// <param name="Title">Tab title.</param>
/// <param name="Path">Folder of the area on the player.</param>
/// <param name="Tree">The folder's contents, or null if the player has no such folder.</param>
public sealed record ContentArea(string Title, string Path, FolderNode? Tree)
{
    /// <summary>Folder of audiobooks on Sony players.</summary>
    public const string AudiobooksPath = "\\AudioBooks\\";

    /// <summary>Folder of FM and voice recordings on Sony players.</summary>
    public const string RecordingsPath = "\\Record\\";

    /// <summary>The three areas in tab order; music comes from the capability file.</summary>
    /// <param name="capability">The player's capability.</param>
    public static IReadOnlyList<(string Title, string Path)> All(DeviceCapability capability) =>
    [
        ("Music", capability.MusicRoot),
        ("Audiobooks", AudiobooksPath),
        ("Recordings", RecordingsPath),
    ];
}
