namespace TuneDeck.Core.Devices;

/// <summary>One file or folder inside a device folder.</summary>
/// <param name="Name">Name as reported by the device; not yet checked for safety.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="Size">Size in bytes; 0 for folders.</param>
public sealed record DeviceEntry(string Name, bool IsFolder, long Size);
