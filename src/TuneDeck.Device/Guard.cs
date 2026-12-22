using System.Runtime.InteropServices;
using MediaDevices;
using TuneDeck.Core.Devices;

namespace TuneDeck.Device;

/// <summary>Turns the library's and COM's failures into <see cref="DeviceException"/>.</summary>
internal static class Guard
{
    public static T Run<T>(string action, Func<T> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (IsDeviceFailure(ex))
        {
            throw new DeviceException($"Device failure while {action}.", ex);
        }
    }

    /// <summary>Failures that mean the device misbehaved or went away, not a bug in TuneDeck.</summary>
    public static bool IsDeviceFailure(Exception ex) =>
        ex is COMException or IOException or UnauthorizedAccessException or InvalidOperationException
            or ThreadSafeWorkerException or InvalidComObjectException or TimeoutException;
}
