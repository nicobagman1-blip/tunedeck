using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;

namespace TuneDeck.Core.Arrange;

/// <summary>What a tidy-up does (Q9).</summary>
[Flags]
public enum TidyOptions
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Strip video-site noise from names and titles; fill empty title, artist and track tags from the name.</summary>
    CleanUp = 1,

    /// <summary>Move songs to <c>MUSIC\Artist\Album\NN - Title.ext</c>.</summary>
    Arrange = 2,

    /// <summary>Both.</summary>
    Both = CleanUp | Arrange,
}

/// <summary>A song as scanned for a tidy-up: its tags, or why they could not be read.</summary>
/// <param name="Path">Device path.</param>
/// <param name="Size">Size in bytes.</param>
/// <param name="Tags">Its tags, cleaned (T3); null if they could not be read.</param>
/// <param name="Problem">Why the tags could not be read; null if they were.</param>
public sealed record ScannedSong(string Path, long Size, SongTags? Tags, string? Problem);

/// <summary>A song that stays as it is, and why.</summary>
/// <param name="Path">Device path.</param>
/// <param name="Reason">Why, for the preview.</param>
public sealed record SongLeft(string Path, string Reason);

/// <summary>One song's change in a tidy-up: where it goes, and its tags before and after.</summary>
/// <param name="Path">Where the song is now.</param>
/// <param name="NewPath">Where it will be; may equal <paramref name="Path"/> when only tags change.</param>
/// <param name="OldTags">Its tags as scanned.</param>
/// <param name="NewTags">Its tags afterwards.</param>
/// <param name="Numbered">True if its new name got a number because the plain name was taken.</param>
public sealed record SongChange(string Path, string NewPath, SongTags OldTags, SongTags NewTags, bool Numbered)
{
    /// <summary>True if the song goes to another folder.</summary>
    public bool Moves => !DevicePath.AreSame(DevicePath.Parent(Path), DevicePath.Parent(NewPath));

    /// <summary>True if the song's name changes, even only in case.</summary>
    public bool Renames => !string.Equals(DevicePath.Name(Path), DevicePath.Name(NewPath), StringComparison.Ordinal);

    /// <summary>True if any of its tags change.</summary>
    public bool ChangesTags => OldTags != NewTags;

    /// <summary>
    /// The tag change, setting only the fields that differ, so an edit made after the scan to another field is
    /// kept; null if no tag changes.
    /// </summary>
    public TagEdit? Edit
    {
        get
        {
            TagFields fields = TagFields.None;
            fields |= OldTags.Title == NewTags.Title ? TagFields.None : TagFields.Title;
            fields |= OldTags.Artist == NewTags.Artist ? TagFields.None : TagFields.Artist;
            fields |= OldTags.Album == NewTags.Album ? TagFields.None : TagFields.Album;
            fields |= OldTags.TrackNumber == NewTags.TrackNumber ? TagFields.None : TagFields.TrackNumber;
            return fields == TagFields.None ? null : new TagEdit(fields, NewTags);
        }
    }
}
