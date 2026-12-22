using ATL;
using TuneDeck.Core.Tags;

namespace TuneDeck.Tags;

/// <summary>
/// <see cref="ITagFiles"/> over ATL.NET (ADR 0002, ADR 0007): the only code in TuneDeck that uses it.
/// MP3 tags are written as ID3v2.3, which older players read more reliably than ID3v2.4. Every failure
/// becomes a <see cref="TagException"/> with a fixed message, because the library's own messages may
/// quote tag contents (threat model T6).
/// </summary>
public sealed class AtlTagFiles : ITagFiles
{
    static AtlTagFiles()
    {
        // ATL prints stack traces to the console by default; TuneDeck reports failures itself.
        Settings.OutputStacktracesToConsole = false;
    }

    /// <inheritdoc/>
    public SongTags Read(string localPath)
    {
        try
        {
            using var stream = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var track = new Track(stream, Path.GetExtension(localPath), Options());
            RequireKnownFormat(track);
            return new SongTags(track.Title ?? string.Empty, track.Artist ?? string.Empty, track.Album ?? string.Empty, track.TrackNumber);
        }
        catch (TagException)
        {
            throw;
        }
#pragma warning disable CA1031 // A parser fed untrusted files: any error it throws means "tags unreadable" (T3).
        catch (Exception ex)
#pragma warning restore CA1031
        {
            throw new TagException($"Reading tags failed ({ex.GetType().Name}).");
        }
    }

    /// <inheritdoc/>
    public void Write(string localPath, SongTags tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        try
        {
            ReadWriteOptions options = Options();
            var track = new Track(localPath, options);
            RequireKnownFormat(track);
            track.Title = tags.Title;
            track.Artist = tags.Artist;
            track.Album = tags.Album;
            track.TrackNumber = tags.TrackNumber;
            if (!track.Save(null, options))
            {
                throw new TagException("The tag library could not save the file.");
            }
        }
        catch (TagException)
        {
            throw;
        }
#pragma warning disable CA1031 // See Read.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            throw new TagException($"Writing tags failed ({ex.GetType().Name}).");
        }
    }

    // Fresh options per call: ATL's options object is mutable.
    private static ReadWriteOptions Options() => new()
    {
        UseFileNameWhenNoTitle = false,
        ID3v2_tagSubVersion = 3,
        LoadPicturesOnDemand = true,
    };

    private static void RequireKnownFormat(Track track)
    {
        if (track.AudioFormat is null || track.AudioFormat.MainID == Format.UNKNOWN_FORMAT.MainID)
        {
            throw new TagException("Not an audio file the tag library knows.");
        }
    }
}
