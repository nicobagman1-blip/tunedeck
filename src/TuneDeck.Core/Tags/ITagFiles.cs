namespace TuneDeck.Core.Tags;

/// <summary>
/// Reads and writes the tags of audio files on the PC (ADR 0002, ADR 0007). The adapter behind it is
/// the only code that uses the tag library. Tags are untrusted input (threat model T3): callers pass
/// what they read through <see cref="TagRules.Clean"/> before showing or writing it.
/// </summary>
public interface ITagFiles
{
    /// <summary>Reads a file's tags. The file is opened for reading only and never changed.</summary>
    /// <param name="localPath">An audio file on the PC.</param>
    /// <exception cref="TagException">The file or its tags can't be read.</exception>
    SongTags Read(string localPath);

    /// <summary>Replaces the four fields of <see cref="SongTags"/> in a file, keeping its other tags.</summary>
    /// <param name="localPath">A staging copy; never the user's own file.</param>
    /// <param name="tags">The new tags, already cleaned.</param>
    /// <exception cref="TagException">The tags can't be written.</exception>
    void Write(string localPath, SongTags tags);
}
