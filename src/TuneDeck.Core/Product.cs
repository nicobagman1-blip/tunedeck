namespace TuneDeck.Core;

/// <summary>Product identity shown in the UI and used for app-data folder names.</summary>
public static class Product
{
    /// <summary>The product name.</summary>
    public const string Name = "TuneDeck";

    /// <summary>The window title for a given connection state.</summary>
    /// <param name="deviceName">Friendly name of the connected player, or null when none is connected.</param>
    public static string WindowTitle(string? deviceName) =>
        string.IsNullOrWhiteSpace(deviceName) ? $"{Name} - no player connected" : $"{Name} - {deviceName.Trim()}";
}
