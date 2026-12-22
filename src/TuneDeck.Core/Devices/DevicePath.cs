using System.Buffers;

using System.Diagnostics.CodeAnalysis;

namespace TuneDeck.Core.Devices;

/// <summary>Helpers for device paths (backslash-separated, rooted at <c>\</c>).</summary>
public static class DevicePath
{
    /// <summary>The storage root.</summary>
    public const string Root = "\\";

    /// <summary>Longest name accepted for a new file or folder, leaving room for the upload prefix.</summary>
    public const int MaxNewNameLength = 200;

    // Characters FAT, which the player formats its storage with, does not allow in names.
    private static readonly SearchValues<char> FatInvalidChars = SearchValues.Create("<>:\"/\\|?*");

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
    public static bool IsSafeName([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not "." and not ".."
        && !name.Any(c => c is '\\' or '/' || char.IsControl(c));

    /// <summary>
    /// True if a name typed or chosen for a new file or folder is safe and valid on the player:
    /// <see cref="IsSafeName"/>, no characters FAT forbids, no trailing dot or space, not too long.
    /// </summary>
    /// <param name="name">The proposed name.</param>
    public static bool IsValidNewName([NotNullWhen(true)] string? name) =>
        IsSafeName(name)
        && name.Length <= MaxNewNameLength
        && name.AsSpan().IndexOfAny(FatInvalidChars) < 0
        && !name.EndsWith('.')
        && !name.EndsWith(' ')
        && !name.StartsWith(' ');

    /// <summary>Normalises a path to <c>\A\B</c> form: one leading backslash, none trailing.</summary>
    /// <param name="path">Path such as <c>\MUSIC\A\</c>.</param>
    public static string Normalize(string path) => Root + string.Join('\\', Segments(path));

    /// <summary>The folder a path is in; the root for top-level entries.</summary>
    /// <param name="path">File or folder path.</param>
    public static string Parent(string path)
    {
        IReadOnlyList<string> segments = Segments(path);
        return Root + string.Join('\\', segments.Take(Math.Max(0, segments.Count - 1)));
    }

    /// <summary>The last segment of a path; empty for the root.</summary>
    /// <param name="path">File or folder path.</param>
    public static string Name(string path)
    {
        IReadOnlyList<string> segments = Segments(path);
        return segments.Count == 0 ? string.Empty : segments[^1];
    }

    /// <summary>True if every segment of the path is a safe name (no traversal, threat model T1).</summary>
    /// <param name="path">Path to check.</param>
    public static bool IsSafePath(string? path) =>
        path is not null && path.StartsWith('\\') && Segments(path).All(IsSafeName);

    /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or lies below it, ignoring case.</summary>
    /// <param name="path">Path to test.</param>
    /// <param name="folder">Folder that may contain it.</param>
    public static bool IsSameOrInside(string path, string folder)
    {
        IReadOnlyList<string> inner = Segments(path);
        IReadOnlyList<string> outer = Segments(folder);
        return inner.Count >= outer.Count
            && outer.Select((segment, i) => string.Equals(segment, inner[i], StringComparison.OrdinalIgnoreCase)).All(same => same);
    }

    /// <summary>True if two paths name the same entry, ignoring case (FAT is case-insensitive).</summary>
    /// <param name="a">First path.</param>
    /// <param name="b">Second path.</param>
    public static bool AreSame(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
}
