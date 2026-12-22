using System.Globalization;
using System.Text;
using TuneDeck.Core.Tags;

namespace TuneDeck.Core.Tests.Fakes;

/// <summary>
/// Tags kept as a first line in the file ("#TAGS title|artist|album|track"), so a tag edit really changes
/// the bytes that are uploaded. A file starting with "BAD" has malformed tags.
/// </summary>
public sealed class FakeTagFiles : ITagFiles
{
    private const string Marker = "#TAGS ";

    /// <summary>When set, every write fails like a tag library error.</summary>
    public bool FailWrites { get; set; }

    /// <summary>Every file read, as full paths.</summary>
    public List<string> Reads { get; } = [];

    /// <summary>Every file written, as full paths.</summary>
    public List<string> Written { get; } = [];

    /// <summary>Song content with the given tags and some "audio".</summary>
    public static byte[] Song(SongTags tags, int audioBytes = 2000) =>
        [.. Encoding.UTF8.GetBytes(Line(tags)), .. Audio(audioBytes)];

    /// <summary>Song content whose tags can't be parsed.</summary>
    public static byte[] Malformed(int audioBytes = 2000) => [.. "BAD"u8, .. Audio(audioBytes)];

    /// <summary>The tags in song content made by <see cref="Song"/>.</summary>
    public static SongTags TagsOf(byte[] content)
    {
        string text = Encoding.UTF8.GetString(content);
        if (!text.StartsWith(Marker, StringComparison.Ordinal))
        {
            return SongTags.Empty;
        }

        string[] fields = text[Marker.Length..text.IndexOf('\n', StringComparison.Ordinal)].Split('|');
        int? track = fields[3].Length == 0 ? null : int.Parse(fields[3], CultureInfo.InvariantCulture);
        return new SongTags(fields[0], fields[1], fields[2], track);
    }

    public SongTags Read(string localPath)
    {
        Reads.Add(localPath);
        byte[] content = File.ReadAllBytes(localPath);
        if (content.AsSpan().StartsWith("BAD"u8))
        {
            throw new TagException("Fake malformed tags.");
        }

        return TagsOf(content);
    }

    public void Write(string localPath, SongTags tags)
    {
        if (FailWrites)
        {
            throw new TagException("Fake write failure.");
        }

        Written.Add(localPath);
        byte[] content = File.ReadAllBytes(localPath);
        string text = Encoding.UTF8.GetString(content);
        int audioStart = text.StartsWith(Marker, StringComparison.Ordinal)
            ? Encoding.UTF8.GetByteCount(text[..(text.IndexOf('\n', StringComparison.Ordinal) + 1)])
            : 0;
        File.WriteAllBytes(localPath, [.. Encoding.UTF8.GetBytes(Line(tags)), .. content[audioStart..]]);
    }

    private static string Line(SongTags tags) =>
        $"{Marker}{tags.Title}|{tags.Artist}|{tags.Album}|{tags.TrackNumber?.ToString(CultureInfo.InvariantCulture)}\n";

    private static byte[] Audio(int size) => Enumerable.Range(0, size).Select(i => (byte)('a' + (i % 26))).ToArray();
}
