namespace TuneDeck.Core.Devices;

/// <summary>A portable device as listed by discovery, before it is opened.</summary>
/// <param name="Id">Stable identifier used to tell whether the device is still plugged in.</param>
/// <param name="FriendlyName">Name Windows shows for the device, such as "WALKMAN NWZ-B172F".</param>
/// <param name="Manufacturer">Manufacturer reported by the device; may be empty.</param>
public sealed record DeviceInfo(string Id, string FriendlyName, string Manufacturer);
