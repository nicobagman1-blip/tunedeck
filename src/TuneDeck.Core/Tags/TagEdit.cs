namespace TuneDeck.Core.Tags;

/// <summary>Which of the <see cref="SongTags"/> fields a <see cref="TagEdit"/> sets.</summary>
[Flags]
public enum TagFields
{
    /// <summary>No field.</summary>
    None = 0,

    /// <summary>The title.</summary>
    Title = 1,

    /// <summary>The artist.</summary>
    Artist = 2,

    /// <summary>The album.</summary>
    Album = 4,

    /// <summary>The track number.</summary>
    TrackNumber = 8,

    /// <summary>Every field, as for one song.</summary>
    All = Title | Artist | Album | TrackNumber,
}

/// <summary>
/// A change to a song's tags: the fields in <paramref name="Fields"/> get their value from
/// <paramref name="Values"/>, the others keep the song's own. A folder edit sets artist and album only.
/// </summary>
/// <param name="Fields">The fields to set.</param>
/// <param name="Values">The new values; fields not in <paramref name="Fields"/> are ignored.</param>
public sealed record TagEdit(TagFields Fields, SongTags Values)
{
    /// <summary>The tags after the change, cleaned and capped (T3).</summary>
    /// <param name="current">The song's tags now.</param>
    public SongTags ApplyTo(SongTags current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return TagRules.Clean(new SongTags(
            Fields.HasFlag(TagFields.Title) ? Values.Title : current.Title,
            Fields.HasFlag(TagFields.Artist) ? Values.Artist : current.Artist,
            Fields.HasFlag(TagFields.Album) ? Values.Album : current.Album,
            Fields.HasFlag(TagFields.TrackNumber) ? Values.TrackNumber : current.TrackNumber));
    }
}
