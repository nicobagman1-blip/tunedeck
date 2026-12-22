namespace TuneDeck.Core.Tags;

/// <summary>
/// A file whose tags can't be read or written. The message is a fixed text safe to log: it never holds
/// tag contents (threat model T6), so the tag library's own error is not attached.
/// </summary>
public sealed class TagException : Exception
{
    /// <summary>Creates the exception.</summary>
    public TagException()
    {
    }

    /// <summary>Creates the exception with a message for the log.</summary>
    /// <param name="message">What failed; no tag contents.</param>
    public TagException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the error behind it.</summary>
    /// <param name="message">What failed; no tag contents.</param>
    /// <param name="innerException">The original error; only errors known to hold no tag contents.</param>
    public TagException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
