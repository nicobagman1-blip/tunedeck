namespace TuneDeck.Core.Tests.Fakes;

/// <summary>Ready-made fake players.</summary>
public static class Players
{
    public static string Nwz172fCapability { get; } =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Capabilities", "nwz-b172f-capability_00.xml"));

    /// <summary>A player laid out like the NWZ-B172F, with a few songs.</summary>
    public static FakeStorage Walkman(string id = "walkman-1") =>
        new FakeStorage(id: id)
            .AddFile("\\Setup.exe", 5000)
            .AddFile("\\DevIcon.fil", 300)
            .AddFile("\\DevLogo.fil", 300)
            .AddFile("\\capability_00.xml", Nwz172fCapability)
            .AddFile("\\MUSIC\\Beta\\Album\\02 - Two.mp3", 3000)
            .AddFile("\\MUSIC\\Beta\\Album\\01 - One.mp3", 2000)
            .AddFile("\\MUSIC\\alpha\\Song.wma", 1500)
            .AddFile("\\MUSIC\\Loose.mp3", 500)
            .AddFolder("\\AudioBooks")
            .AddFile("\\Record\\FM\\FM001.mp3", 700)
            .AddFolder("\\Record\\Voice");

    /// <summary>An Android phone: no capability file, not Sony.</summary>
    public static FakeStorage Phone() =>
        new FakeStorage("Pixel 9", "phone-1", "Google").AddFile("\\DCIM\\img.jpg", 10);
}
