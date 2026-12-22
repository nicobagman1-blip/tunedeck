namespace TuneDeck.Core.Devices;

/// <summary>A failure talking to the device, such as an unplug in the middle of a read.</summary>
public sealed class DeviceException : Exception
{
    /// <summary>Creates the exception.</summary>
    public DeviceException()
    {
    }

    /// <summary>Creates the exception with a message for the log.</summary>
    /// <param name="message">What was being done; shown only in the log.</param>
    public DeviceException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception wrapping the library's error.</summary>
    /// <param name="message">What was being done; shown only in the log.</param>
    /// <param name="innerException">The original error.</param>
    public DeviceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
