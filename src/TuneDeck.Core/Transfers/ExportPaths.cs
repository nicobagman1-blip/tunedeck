using System.Globalization;

namespace TuneDeck.Core.Transfers;

/// <summary>
/// Where an exported recording goes on the PC (Q12, threat model T1): every folder and file name comes from
/// the player, so each one is sanitised by <see cref="LocalPaths"/> and the result must stay inside the folder
/// the user chose. A name that is taken gets a number, so no PC file is ever overwritten.
/// </summary>
public static class ExportPaths
{
    /// <summary>Highest number tried for a taken name, as in the tidy-up's clash rule (Q18).</summary>
    public const int MaxNumber = 99;

    /// <summary>Refusal for a device name that can't be turned into a safe PC name.</summary>
    public const string UnsafeName = "This name can't be used safely on the PC, so the file is left on the player.";

    /// <summary>
    /// The PC folder for a file: the chosen folder, then each device folder name, sanitised. Every step must
    /// be directly inside the one before, so the result can't leave <paramref name="pcRoot"/>.
    /// </summary>
    /// <param name="pcRoot">The folder the user chose; a full path.</param>
    /// <param name="deviceFolders">Folder names from the player, outermost first; empty for the chosen folder itself.</param>
    /// <exception cref="ArgumentException">A name is not one safe segment, or the result would leave the folder.</exception>
    public static string FolderFor(string pcRoot, IEnumerable<string> deviceFolders)
    {
        ArgumentException.ThrowIfNullOrEmpty(pcRoot);
        ArgumentNullException.ThrowIfNull(deviceFolders);
        if (!Path.IsPathFullyQualified(pcRoot))
        {
            throw new ArgumentException("The chosen folder must be a full path.", nameof(pcRoot));
        }

        string current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pcRoot));
        foreach (string name in deviceFolders)
        {
            current = LocalPaths.Combine(current, name);
        }

        return current;
    }

    /// <summary>
    /// The names to try for a file, in order: its sanitised name, then "Name (2).ext" up to
    /// <see cref="MaxNumber"/>.
    /// </summary>
    /// <param name="deviceName">File name from the player.</param>
    /// <exception cref="ArgumentException">The name is not one safe segment.</exception>
    public static IEnumerable<string> Candidates(string deviceName)
    {
        string name = LocalPaths.SanitizeName(deviceName);
        return Numbered(name);

        static IEnumerable<string> Numbered(string name)
        {
            yield return name;
            string extension = Path.GetExtension(name);
            string stem = name[..^extension.Length];
            for (int n = 2; n <= MaxNumber; n++)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"{stem} ({n}){extension}");
            }
        }
    }

    /// <summary>Checks a file's PC folder and name can be built safely; null if so, else the reason.</summary>
    /// <param name="pcRoot">The folder the user chose.</param>
    /// <param name="deviceFolders">Folder names from the player, outermost first.</param>
    /// <param name="deviceName">File name from the player.</param>
    public static string? Check(string pcRoot, IEnumerable<string> deviceFolders, string deviceName)
    {
        try
        {
            LocalPaths.Combine(FolderFor(pcRoot, deviceFolders), deviceName);
            return null;
        }
        catch (ArgumentException)
        {
            return UnsafeName;
        }
    }
}
