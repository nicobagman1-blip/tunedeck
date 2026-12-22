using System.Text;
using TuneDeck.Core.Devices;

namespace TuneDeck.Core;

/// <summary>
/// Builds PC paths from names that came from the player (threat model T1): only a sanitised file name
/// is ever joined to a folder, and the result is checked to stay inside that folder.
/// </summary>
public static class LocalPaths
{
    /// <summary>Longest local file name produced, so deep app-data folders stay under the path limit.</summary>
    public const int MaxNameLength = 150;

    private static readonly HashSet<char> InvalidChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// Turns a device name into a valid Windows file name. Traversal names ("..", separators, control
    /// characters) are rejected rather than repaired.
    /// </summary>
    /// <param name="name">Name as reported by the player.</param>
    /// <exception cref="ArgumentException">The name is not one safe path segment.</exception>
    public static string SanitizeName(string name)
    {
        if (!DevicePath.IsSafeName(name))
        {
            throw new ArgumentException("Not a single, safe path segment.", nameof(name));
        }

        var clean = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            clean.Append(InvalidChars.Contains(c) ? '_' : c);
        }

        string result = clean.ToString().Trim().TrimEnd('.');
        string extension = Path.GetExtension(result);
        if (result.Length > MaxNameLength)
        {
            string keep = extension.Length < 16 ? extension : string.Empty;
            result = result[..(MaxNameLength - keep.Length)].TrimEnd('.', ' ') + keep;
        }

        string stem = result.Split('.')[0];
        if (result.Length == 0 || ReservedNames.Contains(stem.TrimEnd()))
        {
            result = "_" + result;
        }

        return result;
    }

    /// <summary>Joins a folder and a sanitised name, and checks the result is directly inside the folder.</summary>
    /// <param name="folder">Local folder.</param>
    /// <param name="deviceName">Name from the player; sanitised here.</param>
    /// <exception cref="ArgumentException">The name would leave the folder.</exception>
    public static string Combine(string folder, string deviceName)
    {
        string root = Path.GetFullPath(folder);
        string full = Path.GetFullPath(Path.Combine(root, SanitizeName(deviceName)));
        if (!IsDirectlyInside(full, root))
        {
            throw new ArgumentException("The name leads outside the target folder.", nameof(deviceName));
        }

        return full;
    }

    /// <summary>True if <paramref name="path"/> is an entry directly inside <paramref name="folder"/>.</summary>
    /// <param name="path">Full local path.</param>
    /// <param name="folder">Full local folder path.</param>
    public static bool IsDirectlyInside(string path, string folder) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(path) ?? string.Empty),
            Path.TrimEndingDirectorySeparator(folder),
            StringComparison.OrdinalIgnoreCase);
}
