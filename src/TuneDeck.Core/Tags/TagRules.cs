using System.Globalization;
using System.Text;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tags;

/// <summary>
/// Which files TuneDeck edits tags on, and how tag text is cleaned (Q17, threat model T3). Tags come
/// from files of unknown origin: every value is cleaned and capped before it is shown or written.
/// </summary>
public static class TagRules
{
    /// <summary>Longest title, artist or album kept, in characters.</summary>
    public const int MaxTextLength = 250;

    /// <summary>Highest track number kept.</summary>
    public const int MaxTrackNumber = 999;

    /// <summary>Largest file whose tags are read or written (T3: bounds what the tag library parses).</summary>
    public const long MaxFileBytes = 200L * 1024 * 1024;

    /// <summary>Refusal for a file whose tags TuneDeck doesn't edit.</summary>
    public const string NotEditable = "TuneDeck changes tags only on MP3 and WMA files in the Music and Audiobooks tabs.";

    /// <summary>Refusal for a file over <see cref="MaxFileBytes"/>.</summary>
    public const string TooLarge = "This file is too large for TuneDeck to change its tags.";

    /// <summary>Refusal for a file whose tags can't be read or written.</summary>
    public const string Unreadable = "This song's tags can't be read or changed. The file may be damaged.";

    /// <summary>Formats whose tags are edited: the player's formats (Q10), lower case, without the dot.</summary>
    public static IReadOnlyList<string> Formats { get; } = ["mp3", "wma"];

    /// <summary>True if the file name has a format whose tags TuneDeck edits.</summary>
    /// <param name="fileName">File name or path.</param>
    public static bool IsEditableFormat(string fileName)
    {
        string extension = Path.GetExtension(fileName).TrimStart('.');
        return Formats.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Checks the tags of a song on the player may be read and changed: MP3 and WMA in Music and Audiobooks (Q17, Q20).</summary>
    /// <param name="capability">The player's capability.</param>
    /// <param name="path">The song's device path.</param>
    /// <returns>Null if allowed, else the reason.</returns>
    public static string? CheckOnPlayer(DeviceCapability capability, string path)
    {
        ArgumentNullException.ThrowIfNull(capability);
        if (TransferRules.CheckExisting(capability, path) is { } problem)
        {
            return problem;
        }

        bool taggedArea = DevicePath.IsSameOrInside(path, capability.MusicRoot) || DevicePath.IsSameOrInside(path, ContentArea.AudiobooksPath);
        return taggedArea && IsEditableFormat(DevicePath.Name(path))
            ? TransferRules.CheckAdd(capability, DevicePath.Name(path), DevicePath.Parent(path))
            : NotEditable;
    }

    /// <summary>Checks the size of a file before its tags are parsed.</summary>
    /// <param name="size">Size in bytes.</param>
    /// <returns>Null if allowed, else the reason.</returns>
    public static string? CheckSize(long size) => size > MaxFileBytes ? TooLarge : null;

    /// <summary>Cleans every field of <paramref name="tags"/>: see <see cref="CleanText"/> and <see cref="CleanTrackNumber"/>.</summary>
    /// <param name="tags">Tags as read or entered.</param>
    public static SongTags Clean(SongTags tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        return new SongTags(CleanText(tags.Title), CleanText(tags.Artist), CleanText(tags.Album), CleanTrackNumber(tags.TrackNumber));
    }

    /// <summary>
    /// Replaces line breaks and other control characters with spaces, joins runs of spaces, trims, and cuts
    /// to <see cref="MaxTextLength"/> characters without splitting a character made of several code units.
    /// </summary>
    /// <param name="text">Text as read or entered; null becomes empty.</param>
    public static string CleanText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(text.Length, MaxTextLength + 1));
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c);
            if (builder.Length > MaxTextLength)
            {
                break;
            }
        }

        string clean = builder.ToString();
        if (clean.Length <= MaxTextLength)
        {
            return clean;
        }

        StringInfo elements = new(clean);
        int count = elements.LengthInTextElements;
        while (count > 0 && elements.SubstringByTextElements(0, count).Length > MaxTextLength)
        {
            count--;
        }

        return elements.SubstringByTextElements(0, count).TrimEnd();
    }

    /// <summary>Keeps a track number from 1 to <see cref="MaxTrackNumber"/>; anything else becomes null.</summary>
    /// <param name="number">Track number as read or entered.</param>
    public static int? CleanTrackNumber(int? number) => number is >= 1 and <= MaxTrackNumber ? number : null;

    /// <summary>Parses a track number typed by the user.</summary>
    /// <param name="text">The text; empty means no track number.</param>
    /// <param name="number">The number, or null for empty text.</param>
    /// <returns>False if the text is not empty and not a number from 1 to <see cref="MaxTrackNumber"/>.</returns>
    public static bool TryParseTrackNumber(string? text, out int? number)
    {
        number = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && CleanTrackNumber(value) is { } valid)
        {
            number = valid;
            return true;
        }

        return false;
    }
}
