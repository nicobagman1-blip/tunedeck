using System.Globalization;
using TuneDeck.Core;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;

namespace TuneDeck.App.ViewModels;

/// <summary>The Device page (Q4): storage, formats, depth limit and where those came from.</summary>
/// <param name="snapshot">The connected player.</param>
public sealed class DeviceViewModel(DeviceSnapshot snapshot)
{
    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;

    /// <summary>Name Windows shows for the player.</summary>
    public string Name { get; } = snapshot.Device.FriendlyName;

    /// <summary>Model from the capability file.</summary>
    public string Model { get; } = snapshot.Capability.Model ?? "Not stated by the player";

    /// <summary>Used share of the storage, 0 to 100.</summary>
    public double UsedPercent { get; } = snapshot.Space.UsedFraction * 100;

    /// <summary>Free and total space.</summary>
    public string StorageText { get; } = string.Format(
        Culture,
        "{0} free of {1} ({2:0}% used)",
        ByteSize.Format(snapshot.Space.FreeBytes, Culture),
        ByteSize.Format(snapshot.Space.TotalBytes, Culture),
        snapshot.Space.UsedFraction * 100);

    /// <summary>Used space, and exact byte counts for checking against other tools.</summary>
    public string StorageDetail { get; } = string.Format(
        Culture,
        "{0} used. Total {1:N0} bytes, free {2:N0} bytes.",
        ByteSize.Format(snapshot.Space.UsedBytes, Culture),
        snapshot.Space.TotalBytes,
        snapshot.Space.FreeBytes);

    /// <summary>Playable formats, such as "MP3, WMA".</summary>
    public string Formats { get; } = string.Join(", ", snapshot.Capability.Formats.Select(f => f.ToUpperInvariant()));

    /// <summary>The music folder.</summary>
    public string MusicFolder { get; } = snapshot.Capability.MusicRoot;

    /// <summary>The folder depth limit.</summary>
    public string DepthLimit { get; } = string.Format(Culture, "{0} folder levels inside {1}", snapshot.Capability.MaxDepth, snapshot.Capability.MusicRoot);

    /// <summary>True when the values are defaults.</summary>
    public bool UsedDefaults { get; } = snapshot.Capability.UsedDefaults;

    /// <summary>Where the formats and limits came from.</summary>
    public string CapabilitySource { get; } = snapshot.Capability.Source switch
    {
        Core.Capabilities.CapabilitySource.CapabilityFile => $"Read from the player's {CapabilityParser.FileName}.",
        Core.Capabilities.CapabilitySource.DefaultsFileMissing =>
            $"The player has no {CapabilityParser.FileName}, so TuneDeck uses safe defaults: MP3 only, {DeviceCapability.DefaultMusicRoot}, {DeviceCapability.DefaultMaxDepth} levels.",
        _ => $"The player's {CapabilityParser.FileName} could not be read, so TuneDeck uses safe defaults: MP3 only, {DeviceCapability.DefaultMusicRoot}, {DeviceCapability.DefaultMaxDepth} levels.",
    };
}
