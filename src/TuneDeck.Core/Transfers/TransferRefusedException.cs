namespace TuneDeck.Core.Transfers;

/// <summary>
/// A change refused before anything was done to the player (ADR 0004): the message is a fixed,
/// user-facing reason such as "The player can't play .flac files".
/// </summary>
public sealed class TransferRefusedException : Exception
{
    /// <summary>Creates the exception.</summary>
    public TransferRefusedException()
    {
    }

    /// <summary>Creates the exception with the reason shown to the user.</summary>
    /// <param name="message">Why the change was refused.</param>
    public TransferRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the reason and the error behind it.</summary>
    /// <param name="message">Why the change was refused.</param>
    /// <param name="innerException">The original error.</param>
    public TransferRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
