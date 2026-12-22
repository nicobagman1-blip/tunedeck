using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Browsing;

/// <summary>Everything the UI shows about a connected player, read once on connect (ADR 0003).</summary>
/// <param name="Device">The device.</param>
/// <param name="Capability">Formats, music folder and depth limit.</param>
/// <param name="Space">Total and free storage.</param>
/// <param name="Areas">Music, Audiobooks and Recordings, in tab order.</param>
public sealed record DeviceSnapshot(
    DeviceInfo Device,
    DeviceCapability Capability,
    StorageSpace Space,
    IReadOnlyList<ContentArea> Areas);
