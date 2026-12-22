using System.Text;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Tests.Fakes;

namespace TuneDeck.Core.Tests.Capabilities;

public class CapabilityParserTests
{
    private const string Ns = "http://xmlns.sony.net/walkman/capability";

    private static DeviceCapability Parse(string xml) =>
        CapabilityParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private static string Capability(string formats = "<Audio><Format><Extension>mp3</Extension></Format></Audio>",
        string path = """<Path content-type="sound" depth="6"><Target>\MUSIC\</Target></Path>""") =>
        $"""<?xml version="1.0"?><Devices xmlns="{Ns}"><Device><PlaybackCapabilities>{formats}</PlaybackCapabilities><FileSystem>{path}</FileSystem></Device></Devices>""";

    private static void AssertDefaults(DeviceCapability capability, CapabilitySource source)
    {
        Assert.Equal(source, capability.Source);
        Assert.True(capability.UsedDefaults);
        Assert.Equal(["mp3"], capability.Formats);
        Assert.Equal("\\MUSIC\\", capability.MusicRoot);
        Assert.Equal(6, capability.MaxDepth);
        Assert.False(string.IsNullOrEmpty(capability.FallbackReason));
    }

    [Fact]
    public void RealNwzB172fFile_GivesMp3AndWma_MusicFolder_Depth6()
    {
        DeviceCapability capability = Parse(Players.Nwz172fCapability);

        Assert.Equal(CapabilitySource.CapabilityFile, capability.Source);
        Assert.False(capability.UsedDefaults);
        Assert.Equal(["mp3", "wma"], capability.Formats);
        Assert.Equal("\\MUSIC\\", capability.MusicRoot);
        Assert.Equal(6, capability.MaxDepth);
        Assert.Equal("NWZ-B172(F)", capability.Model);
        Assert.Null(capability.FallbackReason);
    }

    [Fact]
    public void MissingFile_GivesDefaults_FlaggedMissing() =>
        AssertDefaults(CapabilityParser.Parse(null), CapabilitySource.DefaultsFileMissing);

    [Theory]
    [InlineData("")]
    [InlineData("not xml at all")]
    [InlineData("<Devices><Device>")]
    [InlineData("<Devices><Device></Devices>")]
    public void MalformedFile_GivesDefaults_FlaggedInvalid(string xml) =>
        AssertDefaults(Parse(xml), CapabilitySource.DefaultsFileInvalid);

    [Fact]
    public void EntityExpansionAttack_IsRejected_NotExpanded()
    {
        const string billionLaughs = """
            <?xml version="1.0"?>
            <!DOCTYPE Devices [
              <!ENTITY a "aaaaaaaaaa">
              <!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;">
              <!ENTITY c "&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;">
              <!ENTITY d "&c;&c;&c;&c;&c;&c;&c;&c;&c;&c;">
            ]>
            <Devices><Device><Identification><Model>&d;</Model></Identification></Device></Devices>
            """;

        AssertDefaults(Parse(billionLaughs), CapabilitySource.DefaultsFileInvalid);
    }

    [Fact]
    public void ExternalEntity_IsNeverResolved()
    {
        string secret = Path.Combine(Path.GetTempPath(), $"tunedeck-xxe-{Guid.NewGuid():N}.txt");
        File.WriteAllText(secret, "mp3");
        try
        {
            string xxe = $"""
                <?xml version="1.0"?>
                <!DOCTYPE Devices [ <!ENTITY ext SYSTEM "file:///{secret.Replace('\\', '/')}"> ]>
                {Capability(formats: "<Audio><Format><Extension>&ext;</Extension></Format></Audio>")[21..]}
                """;

            DeviceCapability capability = Parse(xxe);

            AssertDefaults(capability, CapabilitySource.DefaultsFileInvalid);
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public void OversizedFile_GivesDefaults_WithoutParsing()
    {
        string padding = new(' ', CapabilityParser.MaxFileBytes);
        AssertDefaults(Parse(Capability() + padding), CapabilitySource.DefaultsFileInvalid);
    }

    [Fact]
    public void FileJustUnderTheLimit_IsAccepted()
    {
        string xml = Capability();
        string padded = xml + new string(' ', CapabilityParser.MaxFileBytes - Encoding.UTF8.GetByteCount(xml));
        Assert.Equal(CapabilitySource.CapabilityFile, Parse(padded).Source);
    }

    [Fact]
    public void ExtensionsAreTrimmedLowerCasedAndDeduplicated()
    {
        string formats = "<Audio><Format><Extension> MP3 </Extension><Extension>mp3</Extension></Format></Audio>"
            + "<Audio><Format><Extension>WMA</Extension></Format></Audio>";
        Assert.Equal(["mp3", "wma"], Parse(Capability(formats: formats)).Formats);
    }

    [Theory]
    [InlineData("<Audio><Format><Extension>mp3;rm -rf</Extension></Format></Audio>")]
    [InlineData("<Audio><Format><Extension>../x</Extension></Format></Audio>")]
    [InlineData("<Audio><Format></Format></Audio>")]
    [InlineData("")]
    public void InvalidOrMissingFormats_GiveDefaults(string formats) =>
        AssertDefaults(Parse(Capability(formats: formats)), CapabilitySource.DefaultsFileInvalid);

    [Theory]
    [InlineData("""<Path content-type="sound" depth="0"><Target>\MUSIC\</Target></Path>""")]
    [InlineData("""<Path content-type="sound" depth="-1"><Target>\MUSIC\</Target></Path>""")]
    [InlineData("""<Path content-type="sound" depth="999"><Target>\MUSIC\</Target></Path>""")]
    [InlineData("""<Path content-type="sound" depth="six"><Target>\MUSIC\</Target></Path>""")]
    [InlineData("""<Path content-type="sound"><Target>\MUSIC\</Target></Path>""")]
    [InlineData("""<Path content-type="sound" depth="6"><Target>\..\Windows\</Target></Path>""")]
    [InlineData("""<Path content-type="sound" depth="6"><Target>C:\Windows\</Target></Path>""")]
    [InlineData("""<Path content-type="sound" depth="6"><Target>  </Target></Path>""")]
    [InlineData("""<Path content-type="video" depth="6"><Target>\VIDEO\</Target></Path>""")]
    public void InvalidMusicPath_GivesDefaults(string path) =>
        AssertDefaults(Parse(Capability(path: path)), CapabilitySource.DefaultsFileInvalid);

    [Fact]
    public void MusicFolderIsNormalised()
    {
        string path = """<Path content-type="sound" depth="8"><Target>Music\Sub</Target></Path>""";
        DeviceCapability capability = Parse(Capability(path: path));
        Assert.Equal("\\Music\\Sub\\", capability.MusicRoot);
        Assert.Equal(8, capability.MaxDepth);
    }

    [Fact]
    public void FallbackReason_NeverQuotesFileContent()
    {
        DeviceCapability capability = Parse("<Devices><Secret>my private text</Devices>");
        Assert.DoesNotContain("private", capability.FallbackReason, StringComparison.OrdinalIgnoreCase);
    }
}
