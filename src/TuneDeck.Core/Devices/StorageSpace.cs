namespace TuneDeck.Core.Devices;

/// <summary>Capacity of the player's storage.</summary>
/// <param name="TotalBytes">Total capacity in bytes.</param>
/// <param name="FreeBytes">Free space in bytes.</param>
public sealed record StorageSpace(long TotalBytes, long FreeBytes)
{
    /// <summary>Used space in bytes, never negative even if the device reports odd numbers.</summary>
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);

    /// <summary>Used share of the capacity, from 0 to 1.</summary>
    public double UsedFraction => TotalBytes <= 0 ? 0 : Math.Clamp((double)UsedBytes / TotalBytes, 0, 1);
}
