namespace TuneDeck.Core.Logging;

/// <summary>
/// The app's diagnostic log (ADR 0004). Messages hold operations, device paths and error details,
/// never tag contents or PC paths outside a transfer (threat model T6).
/// </summary>
public interface IAppLog
{
    /// <summary>Records a normal event.</summary>
    /// <param name="message">What happened.</param>
    void Info(string message);

    /// <summary>Records a failure.</summary>
    /// <param name="message">What was being done.</param>
    /// <param name="exception">The error, if any.</param>
    void Failure(string message, Exception? exception = null);
}
