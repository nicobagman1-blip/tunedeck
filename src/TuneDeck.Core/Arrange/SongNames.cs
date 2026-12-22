using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Arrange;

/// <summary>What a file name says about a song: artist (empty if it names none), title and track number.</summary>
/// <param name="Artist">Artist, or empty.</param>
/// <param name="Title">Title; empty only for a name with no usable characters.</param>
/// <param name="TrackNumber">Track number from a leading "01 - ", or null.</param>
public sealed record NameParts(string Artist, string Title, int? TrackNumber);

/// <summary>
/// Song names for clean-up and auto-arrange (Q9): strips video-site noise such as "(Official Video)",
/// reads "Artist - Title" names, and builds names the player accepts (threat model T1, T4).
/// Names and tags are untrusted text: everything passes through <see cref="TagRules.CleanText"/>, and the
/// regular expressions are anchored, simple and time-limited.
/// </summary>
public static partial class SongNames
{
    /// <summary>Longest artist, album or "Singles" folder name TuneDeck creates.</summary>
    public const int MaxFolderNameLength = 64;

    /// <summary>Longest file name TuneDeck gives a song, extension included.</summary>
    public const int MaxFileNameLength = 100;

    /// <summary>Folder for an artist's songs that have no album.</summary>
    public const string SinglesFolder = "Singles";

    // Words that make up video-site noise; a bracketed group or trailing part made only of these is dropped
    // if it holds at least one of the strong ones, so "(Music)" or "(With You)" stay.
    private static readonly HashSet<string> NoiseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "official", "video", "audio", "lyric", "lyrics", "visualiser", "visualizer", "visualisation", "visualization",
        "music", "hd", "hq", "4k", "1080p", "720p", "mv", "m", "v", "clip", "videoclip", "with", "and", "the",
    };

    private static readonly HashSet<string> StrongNoiseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "official", "video", "audio", "lyric", "lyrics", "visualiser", "visualizer", "visualisation", "visualization",
        "hd", "hq", "4k", "1080p", "720p", "mv", "videoclip",
    };

    private static readonly char[] SeparatorChars = [' ', '-', '\u2013', '\u2014', '|', '_'];

    /// <summary>Removes video-site noise from a song name or title; returns the text unchanged if nothing else would be left.</summary>
    /// <param name="text">A file name without extension, or a title.</param>
    public static string StripNoise(string? text)
    {
        string clean = TagRules.CleanText(text);
        if (!clean.Contains(' ', StringComparison.Ordinal) && clean.Count(c => c == '_') >= 2)
        {
            // Some download sites write "Artist_-_Title": underscores are the spaces (one alone, as in "12_Title", is not).
            clean = TagRules.CleanText(clean.Replace('_', ' '));
        }

        string stripped = Bracketed().Replace(
            clean,
            m => IsNoise(m.Groups["inner"].Value) || IsVideoId(m.Value) || SiteTag().IsMatch(m.Groups["inner"].Value) ? " " : m.Value);
        stripped = TagRules.CleanText(stripped);
        while (TrailingPart().Match(stripped) is { Success: true } part && IsNoise(part.Groups["tail"].Value))
        {
            stripped = stripped[..part.Index].TrimEnd();
        }

        stripped = stripped.Trim(SeparatorChars);
        return stripped.Length == 0 ? clean : stripped;
    }

    /// <summary>
    /// Reads a file name as "Artist - Title" after stripping noise. A leading one- or two-digit number followed
    /// by ".", "-", "_" or ")" is a track number. Without a spaced dash, the whole name is the title.
    /// </summary>
    /// <param name="fileName">The song's file name, with or without folder and extension.</param>
    public static NameParts Parse(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        string stem = StripNoise(Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]));
        stem = stem.Trim(SeparatorChars);
        int? track = null;
        if (LeadingTrack().Match(stem) is { Success: true } lead)
        {
            track = TagRules.CleanTrackNumber(int.Parse(lead.Groups["n"].Value, CultureInfo.InvariantCulture));
            stem = lead.Groups["rest"].Value.Trim(SeparatorChars);
        }

        Match split = ArtistSeparator().Match(stem);
        if (!split.Success)
        {
            return new NameParts(string.Empty, TagRules.CleanText(stem), track);
        }

        string artist = TagRules.CleanText(stem[..split.Index].Trim(SeparatorChars));
        string title = TagRules.CleanText(stem[(split.Index + split.Length)..].Trim(SeparatorChars));
        return title.Length == 0 ? new NameParts(string.Empty, artist, track) : new NameParts(artist, title, track);
    }

    /// <summary>
    /// Turns text into one folder or file name the player accepts (<see cref="DevicePath.IsValidNewName"/>):
    /// "/", "\", "|" become "-", ":" becomes " - ", a double quote a single one, "*" and "?" go, "&lt;" and "&gt;"
    /// become spaces; no leading or trailing dots or spaces; at most <paramref name="maxLength"/> characters.
    /// Empty if nothing usable is left.
    /// </summary>
    /// <param name="text">A tag value or name.</param>
    /// <param name="maxLength">Longest result.</param>
    public static string SafeSegment(string? text, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
        var builder = new StringBuilder();
        foreach (char c in TagRules.CleanText(text))
        {
            switch (c)
            {
                case '/' or '\\' or '|':
                    builder.Append('-');
                    break;
                case ':':
                    builder.Append(" - ");
                    break;
                case '"':
                    builder.Append('\'');
                    break;
                case '*' or '?':
                    break;
                case '<' or '>':
                    builder.Append(' ');
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        string safe = TagRules.CleanText(builder.ToString()).Trim('.', ' ');
        if (PartialFiles.IsPartial(safe))
        {
            safe = safe[1..];
        }

        if (safe.Length > maxLength)
        {
            safe = Cut(safe, maxLength);
        }

        safe = safe.Trim('.', ' ');
        return DevicePath.IsValidNewName(safe) ? safe : string.Empty;
    }

    /// <summary>The arranged file name "NN - Title.ext" (Q9), or "Title.ext" without a track number; empty if the title has no usable characters.</summary>
    /// <param name="trackNumber">Track number, or null.</param>
    /// <param name="title">The song's title.</param>
    /// <param name="extension">The file's extension, with the dot.</param>
    public static string FileName(int? trackNumber, string title, string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        string prefix = trackNumber is { } n ? n.ToString("00", CultureInfo.InvariantCulture) + " - " : string.Empty;
        string safeTitle = SafeSegment(title, Math.Max(1, MaxFileNameLength - prefix.Length - extension.Length));
        return safeTitle.Length == 0 ? string.Empty : prefix + safeTitle + extension;
    }

    /// <summary>"Name (n).ext": the name used when <paramref name="name"/> is taken, kept within <see cref="MaxFileNameLength"/>.</summary>
    /// <param name="name">The wanted file name.</param>
    /// <param name="number">The counter, from 2.</param>
    public static string Numbered(string name, int number)
    {
        ArgumentNullException.ThrowIfNull(name);
        string extension = Path.GetExtension(name);
        string stem = Path.GetFileNameWithoutExtension(name);
        string suffix = string.Create(CultureInfo.InvariantCulture, $" ({number})");
        int room = Math.Max(1, MaxFileNameLength - suffix.Length - extension.Length);
        return Cut(stem, room).TrimEnd('.', ' ') + suffix + extension;
    }

    private static bool IsNoise(string text)
    {
        string[] words = Words().Matches(text).Select(m => m.Value).ToArray();
        return words.Length > 0 && words.All(NoiseWords.Contains) && words.Any(StrongNoiseWords.Contains);
    }

    // yt-dlp's default name ends in "[<11-character video id>]"; a real word of that length rarely mixes in digits, "-" or "_".
    private static bool IsVideoId(string bracketed) =>
        bracketed.Length == 13 && bracketed[0] == '[' && VideoId().IsMatch(bracketed);

    private static string Cut(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        StringInfo elements = new(text);
        int count = Math.Min(elements.LengthInTextElements, maxLength);
        while (count > 0 && elements.SubstringByTextElements(0, count).Length > maxLength)
        {
            count--;
        }

        return elements.SubstringByTextElements(0, count);
    }

    [GeneratedRegex(@"[(\[{](?<inner>[^()\[\]{}]{1,80})[)\]}]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"\s+[-\u2013\u2014|]\s+(?<tail>[^-\u2013\u2014|]{1,80})$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex TrailingPart();

    [GeneratedRegex(@"^(?<n>\d{1,2})\s*[.\-_)]\s*(?<rest>\S.*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex LeadingTrack();

    [GeneratedRegex(@"\s+[-\u2013\u2014]{1,2}\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex ArtistSeparator();

    // A download site's name such as "(mp3.pm)" or "[www.example.com]"; a fixed list of endings keeps "(Mr.Big)".
    [GeneratedRegex(@"^(www\.)?[a-z0-9-]+(\.[a-z0-9-]+)*\.(com|net|org|ru|pm|info|me|io|to|cc|fm|co|biz|tv|eu|uk|de|fi)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 200)]
    private static partial Regex SiteTag();

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Words();

    [GeneratedRegex(@"^\[(?=[A-Za-z0-9_-]*(?:[0-9_-]|[a-z][A-Z]))[A-Za-z0-9_-]{11}\]$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex VideoId();
}
