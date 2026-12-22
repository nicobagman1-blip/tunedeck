namespace TuneDeck.Core.Tags;

/// <summary>The tags TuneDeck shows and edits (Q17). Text fields are never null; empty means not set.</summary>
/// <param name="Title">Song title.</param>
/// <param name="Artist">Artist.</param>
/// <param name="Album">Album.</param>
/// <param name="TrackNumber">Track number from 1 to <see cref="TagRules.MaxTrackNumber"/>, or null when not set.</param>
public sealed record SongTags(string Title, string Artist, string Album, int? TrackNumber)
{
    /// <summary>No tags set.</summary>
    public static SongTags Empty { get; } = new(string.Empty, string.Empty, string.Empty, null);
}
