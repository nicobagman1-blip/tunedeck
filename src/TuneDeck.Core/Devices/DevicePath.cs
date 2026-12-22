namespace TuneDeck.Core.Devices;

/// <summary>Helpers for device paths (backslash-separated, rooted at <c>\</c>).</summary>
public static class DevicePath
{
    /// <summary>The storage root.</summary>
    public const string Root = "\\";

    /// <summary>Joins a folder path and a child name.</summary>
    /// <param name="folder">Parent folder path.</param>
    /// <param name="name">Child name; must satisfy <see cref="IsSafeName"/>.</param>
    public static string Combine(string folder, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (!IsSafeName(name))
        {
            throw new ArgumentException("Not a single, safe path segment.", nameof(name));
        }

        return folder.TrimEnd('\\') + "\\" + name;
    }

    /// <summary>Splits a path into its folder names, ignoring empty segments.</summary>
    /// <param name="path">Path such as <c>\MUSIC\Artist\</c>.</param>
    public static IReadOnlyList<string> Segments(string path) =>
        path.Split('\\', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// True if a name from the device is one path segment that cannot escape its folder:
    /// not empty, not "." or "..", no separators and no control characters (threat model T1).
    /// </summary>
    /// <param name="name">The name to check.</param>
    public static bool IsSafeName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not "." and not ".."
        && !name.Any(c => c is '\\' or '/' || char.IsControl(c));
}
