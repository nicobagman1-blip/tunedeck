using TuneDeck.Core.Capabilities;

namespace TuneDeck.Core.Browsing;

/// <summary>Sony system files in the storage root: never shown, never changed (Q12).</summary>
public static class ProtectedFiles
{
    private static readonly HashSet<string> RootNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Setup.exe",
        "DevIcon.fil",
        "DevLogo.fil",
        CapabilityParser.FileName,
    };

    /// <summary>The protected names, for display and tests.</summary>
    public static IReadOnlyCollection<string> Names => RootNames;

    /// <summary>True if the entry is a protected system file.</summary>
    /// <param name="folder">Folder the entry is in.</param>
    /// <param name="name">Entry name.</param>
    public static bool IsProtected(string folder, string name) =>
        folder.Trim('\\').Length == 0 && RootNames.Contains(name.Trim());
}
