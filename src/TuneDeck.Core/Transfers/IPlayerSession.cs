using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Transfers;

/// <summary>Gives the transfer queue the connected player, one change at a time.</summary>
public interface IPlayerSession
{
    /// <summary>
    /// Runs <paramref name="action"/> with the player's storage, holding it so nothing else uses it
    /// meanwhile. Throws <see cref="DeviceException"/> if that player is no longer connected.
    /// </summary>
    /// <param name="deviceId">The player the change was planned for.</param>
    /// <param name="action">The change.</param>
    void Use(string deviceId, Action<IDeviceStorage, DeviceCapability> action);
}
