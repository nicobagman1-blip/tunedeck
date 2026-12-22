using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TuneDeck.Core.Capabilities;

/// <summary>
/// Parses a Sony <c>capability_00.xml</c> as untrusted input (ADR 0005, threat model T2): DTDs are
/// prohibited, nothing external is resolved and the size is capped. Any problem yields the defaults,
/// flagged, never an exception.
/// </summary>
public static partial class CapabilityParser
{
    /// <summary>Name of the capability file in the storage root.</summary>
    public const string FileName = "capability_00.xml";

    /// <summary>Largest capability file accepted. The NWZ-B172F's is about 1.5 KB.</summary>
    public const int MaxFileBytes = 64 * 1024;

    /// <summary>Deepest folder limit accepted from the file; anything larger is treated as broken.</summary>
    public const int MaxAcceptedDepth = 32;

    private const int MaxModelLength = 64;

    /// <summary>Reads the capability of a player.</summary>
    /// <param name="xml">The file's content, or null when the player has no capability file.</param>
    public static DeviceCapability Parse(Stream? xml)
    {
        if (xml is null)
        {
            return DeviceCapability.Defaults(CapabilitySource.DefaultsFileMissing, "capability file not found");
        }

        byte[]? content = ReadCapped(xml);
        if (content is null)
        {
            return Invalid("capability file larger than the size limit");
        }

        XDocument document;
        try
        {
            using var buffer = new MemoryStream(content, writable: false);
            using var reader = XmlReader.Create(buffer, SafeSettings());
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            // The exception text can quote file content, so only a fixed reason leaves this method.
            return Invalid("capability file is not well-formed XML or contains a DTD");
        }

        return Interpret(document);
    }

    private static XmlReaderSettings SafeSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = MaxFileBytes,
        MaxCharactersFromEntities = 1024,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CloseInput = false,
    };

    /// <summary>Reads at most <see cref="MaxFileBytes"/>; null if the stream holds more.</summary>
    private static byte[]? ReadCapped(Stream xml)
    {
        using var copy = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = xml.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (copy.Length + read > MaxFileBytes)
            {
                return null;
            }

            copy.Write(chunk, 0, read);
        }

        return copy.ToArray();
    }

    private static DeviceCapability Interpret(XDocument document)
    {
        // Match on local names so models with another namespace version still parse.
        XElement? device = document.Root is { Name.LocalName: "Devices" } root ? Child(root, "Device") : null;
        if (device is null)
        {
            return Invalid("capability file has no Device element");
        }

        string[] formats = Children(Child(device, "PlaybackCapabilities"), "Audio")
            .SelectMany(audio => Children(audio, "Format"))
            .SelectMany(format => Children(format, "Extension"))
            .Select(extension => extension.Value.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (formats.Length == 0 || !formats.All(ExtensionPattern().IsMatch))
        {
            return Invalid("capability file lists no valid audio formats");
        }

        XElement? soundPath = Children(Child(device, "FileSystem"), "Path")
            .FirstOrDefault(path => (string?)path.Attribute("content-type") == "sound");
        if (soundPath is null)
        {
            return Invalid("capability file has no music folder");
        }

        if (!int.TryParse((string?)soundPath.Attribute("depth"), NumberStyles.None, CultureInfo.InvariantCulture, out int depth)
            || depth is < 1 or > MaxAcceptedDepth)
        {
            return Invalid("capability file has no valid depth limit");
        }

        string? musicRoot = NormaliseFolder(Child(soundPath, "Target")?.Value);
        if (musicRoot is null)
        {
            return Invalid("capability file has no valid music folder");
        }

        string? model = Child(Child(device, "Identification"), "Model")?.Value.Trim();
        if (string.IsNullOrEmpty(model) || model.Length > MaxModelLength || model.Any(char.IsControl))
        {
            model = null;
        }

        return new DeviceCapability(formats, musicRoot, depth, model, CapabilitySource.CapabilityFile, null);
    }

    /// <summary>Turns <c>\MUSIC\</c> into a checked folder path, or null if it is unsafe.</summary>
    private static string? NormaliseFolder(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return null;
        }

        string[] segments = target.Trim().Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || !segments.All(FolderNamePattern().IsMatch) || segments.Any(s => s is "." or ".."))
        {
            return null;
        }

        return "\\" + string.Join('\\', segments) + "\\";
    }

    private static DeviceCapability Invalid(string reason) =>
        DeviceCapability.Defaults(CapabilitySource.DefaultsFileInvalid, reason);

    private static XElement? Child(XElement? parent, string localName) =>
        Children(parent, localName).FirstOrDefault();

    private static IEnumerable<XElement> Children(XElement? parent, string localName) =>
        parent?.Elements().Where(e => e.Name.LocalName == localName) ?? [];

    [GeneratedRegex("^[a-z0-9]{1,8}$")]
    private static partial Regex ExtensionPattern();

    [GeneratedRegex(@"^[^\\/:*?""<>|\x00-\x1f]{1,64}$")]
    private static partial Regex FolderNamePattern();
}
