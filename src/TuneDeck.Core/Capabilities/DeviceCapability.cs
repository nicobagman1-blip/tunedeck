namespace TuneDeck.Core.Capabilities;

/// <summary>Where a <see cref="DeviceCapability"/> came from.</summary>
public enum CapabilitySource
{
    /// <summary>Read from the player's capability file.</summary>
    CapabilityFile,

    /// <summary>The player has no capability file; defaults are used.</summary>
    DefaultsFileMissing,

    /// <summary>The capability file could not be read or parsed; defaults are used.</summary>
    DefaultsFileInvalid,
}

/// <summary>What the player can play and where music goes (ADR 0005).</summary>
/// <param name="Formats">Playable file extensions, lower case, without the dot.</param>
/// <param name="MusicRoot">Music folder, such as <c>\MUSIC\</c>.</param>
/// <param name="MaxDepth">Deepest folder level allowed under the music folder.</param>
/// <param name="Model">Model name from the file, if any.</param>
/// <param name="Source">Whether the values came from the file or are defaults.</param>
/// <param name="FallbackReason">Why defaults are used, as a fixed text safe to log; null when read from the file.</param>
public sealed record DeviceCapability(
    IReadOnlyList<string> Formats,
    string MusicRoot,
    int MaxDepth,
    string? Model,
    CapabilitySource Source,
    string? FallbackReason)
{
    /// <summary>Music folder used when the capability file is missing or broken.</summary>
    public const string DefaultMusicRoot = "\\MUSIC\\";

    /// <summary>Depth limit used when the capability file is missing or broken.</summary>
    public const int DefaultMaxDepth = 6;

    /// <summary>True when the values are defaults rather than read from the player.</summary>
    public bool UsedDefaults => Source != CapabilitySource.CapabilityFile;

    /// <summary>The defaults from Q14: MP3 only, <c>\MUSIC\</c>, depth 6.</summary>
    /// <param name="source">Why defaults are used; must not be <see cref="CapabilitySource.CapabilityFile"/>.</param>
    /// <param name="reason">Fixed text explaining why, safe to log.</param>
    public static DeviceCapability Defaults(CapabilitySource source, string reason)
    {
        if (source == CapabilitySource.CapabilityFile)
        {
            throw new ArgumentOutOfRangeException(nameof(source), "Defaults need a fallback source.");
        }

        return new DeviceCapability(["mp3"], DefaultMusicRoot, DefaultMaxDepth, null, source, reason);
    }
}
