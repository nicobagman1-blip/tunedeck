using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tests.Fakes;

namespace TuneDeck.Core.Tests.Browsing;

public class DeviceBrowserTests
{
    private static IEnumerable<FolderNode> Flatten(FolderNode node) =>
        new[] { node }.Concat(node.Children.SelectMany(Flatten));

    [Fact]
    public void RootListing_NeverShowsSonySystemFiles()
    {
        var browser = new DeviceBrowser(Players.Walkman());

        string[] names = browser.ListFolder("\\").Select(e => e.Name).ToArray();

        Assert.Equal(["AudioBooks", "MUSIC", "Record"], names);
        Assert.All(ProtectedFiles.Names, name => Assert.DoesNotContain(name, names, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProtectedNames_AreMatchedIgnoringCase()
    {
        FakeStorage storage = new FakeStorage().AddFile("\\SETUP.EXE").AddFile("\\devicon.FIL").AddFile("\\Song.mp3");
        Assert.Equal(["Song.mp3"], new DeviceBrowser(storage).ListFolder("\\").Select(e => e.Name));
    }

    [Fact]
    public void ProtectedNames_OnlyApplyInTheRoot()
    {
        FakeStorage storage = new FakeStorage().AddFile("\\MUSIC\\Setup.exe");
        Assert.Single(new DeviceBrowser(storage).ListFolder("\\MUSIC"));
    }

    [Fact]
    public void NoTabTree_ContainsSystemFiles()
    {
        DeviceSnapshot snapshot = new DeviceBrowser(Players.Walkman()).Load();

        IEnumerable<string> names = snapshot.Areas.Where(a => a.Tree is not null).SelectMany(a => Flatten(a.Tree!)).Select(n => n.Name);
        Assert.All(ProtectedFiles.Names, name => Assert.DoesNotContain(name, names, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Listing_PutsFoldersFirst_ThenSortsByNameIgnoringCase()
    {
        var browser = new DeviceBrowser(Players.Walkman());
        Assert.Equal(["alpha", "Beta", "Loose.mp3"], browser.ListFolder("\\MUSIC").Select(e => e.Name));
    }

    [Fact]
    public void Listing_SkipsUnsafeNamesFromTheDevice()
    {
        FakeStorage storage = new FakeStorage().AddFolder("\\MUSIC");
        storage.RawEntries.Add(("\\MUSIC", new DeviceEntry("..", IsFolder: true, 0)));
        storage.RawEntries.Add(("\\MUSIC", new DeviceEntry("..\\..\\evil.mp3", IsFolder: false, 1)));
        storage.RawEntries.Add(("\\MUSIC", new DeviceEntry("ok.mp3", IsFolder: false, 1)));

        Assert.Equal(["ok.mp3"], new DeviceBrowser(storage).ListFolder("\\MUSIC").Select(e => e.Name));
    }

    [Fact]
    public void BuildTree_ReadsNestedFolders_WithSizesAndCounts()
    {
        FolderNode? music = new DeviceBrowser(Players.Walkman()).BuildTree("\\MUSIC\\");

        Assert.NotNull(music);
        Assert.Equal("MUSIC", music.Name);
        Assert.Equal(4, music.FileCount);
        Assert.Equal(7000, music.Size);
        FolderNode album = music.Children[1].Children[0];
        Assert.Equal("\\MUSIC\\Beta\\Album", album.Path);
        Assert.Equal(["01 - One.mp3", "02 - Two.mp3"], album.Children.Select(c => c.Name));
        Assert.Equal("\\MUSIC\\Beta\\Album\\01 - One.mp3", album.Children[0].Path);
    }

    [Fact]
    public void BuildTree_FindsFoldersIgnoringCase()
    {
        FolderNode? music = new DeviceBrowser(Players.Walkman()).BuildTree("\\music\\");
        Assert.Equal("\\MUSIC", music?.Path);
    }

    [Fact]
    public void BuildTree_MissingFolder_IsNull() =>
        Assert.Null(new DeviceBrowser(Players.Walkman()).BuildTree("\\Podcasts\\"));

    [Fact]
    public void BuildTree_StopsAtTheDepthCap()
    {
        string deep = string.Concat(Enumerable.Range(1, DeviceBrowser.MaxTreeDepth + 3).Select(i => $"\\d{i}"));
        FakeStorage storage = new FakeStorage().AddFile("\\MUSIC" + deep + "\\song.mp3");

        FolderNode? tree = new DeviceBrowser(storage).BuildTree("\\MUSIC");

        FolderNode last = Flatten(tree!).Last();
        Assert.True(last.ChildrenOmitted);
        Assert.Equal(DeviceBrowser.MaxTreeDepth, DevicePath.Segments(last.Path).Count - 1);
    }

    [Fact]
    public void ReadCapability_FromThePlayer()
    {
        DeviceCapability capability = new DeviceBrowser(Players.Walkman()).ReadCapability();
        Assert.Equal(["mp3", "wma"], capability.Formats);
        Assert.False(capability.UsedDefaults);
    }

    [Fact]
    public void ReadCapability_NoFile_GivesFlaggedDefaults()
    {
        DeviceCapability capability = new DeviceBrowser(new FakeStorage().AddFolder("\\MUSIC")).ReadCapability();
        Assert.Equal(CapabilitySource.DefaultsFileMissing, capability.Source);
    }

    [Fact]
    public void ReadCapability_HugeFile_IsNotOpened()
    {
        FakeStorage storage = new FakeStorage().AddFile("\\capability_00.xml", CapabilityParser.MaxFileBytes + 1);
        DeviceCapability capability = new DeviceBrowser(storage).ReadCapability();
        Assert.Equal(CapabilitySource.DefaultsFileInvalid, capability.Source);
    }

    [Fact]
    public void Load_GivesDeviceSpaceCapabilityAndThreeAreas()
    {
        FakeStorage storage = Players.Walkman();

        DeviceSnapshot snapshot = new DeviceBrowser(storage).Load();

        Assert.Equal("WALKMAN NWZ-B172F", snapshot.Device.FriendlyName);
        Assert.Equal(storage.Space, snapshot.Space);
        Assert.Equal(6, snapshot.Capability.MaxDepth);
        Assert.Equal(["Music", "Audiobooks", "Recordings"], snapshot.Areas.Select(a => a.Title));
        Assert.Equal(4, snapshot.Areas[0].Tree?.FileCount);
        Assert.Empty(snapshot.Areas[1].Tree!.Children);
        Assert.Equal(["FM", "Voice"], snapshot.Areas[2].Tree!.Children.Select(c => c.Name));
    }

    [Fact]
    public void Load_AreaFolderMissing_GivesNullTree()
    {
        FakeStorage storage = new FakeStorage().AddFile("\\MUSIC\\a.mp3");
        DeviceSnapshot snapshot = new DeviceBrowser(storage).Load();
        Assert.Null(snapshot.Areas[1].Tree);
        Assert.Null(snapshot.Areas[2].Tree);
    }

    [Fact]
    public void Load_UsesTheMusicFolderFromTheCapabilityFile()
    {
        string capability = Players.Nwz172fCapability.Replace("\\MUSIC\\", "\\Songs\\", StringComparison.Ordinal);
        FakeStorage storage = new FakeStorage().AddFile("\\capability_00.xml", capability).AddFile("\\Songs\\a.mp3");

        DeviceSnapshot snapshot = new DeviceBrowser(storage).Load();

        Assert.Equal("\\Songs", snapshot.Areas[0].Tree?.Path);
    }

    [Fact]
    public void Load_Unplugged_ThrowsDeviceException()
    {
        FakeStorage storage = Players.Walkman();
        storage.Unplugged = true;
        Assert.Throws<DeviceException>(() => new DeviceBrowser(storage).Load());
    }

    [Fact]
    public void ListFolder_HidesUnfinishedUploads()
    {
        FakeStorage player = Players.Walkman().AddFile("\\MUSIC\\~tdpart~Half.mp3", 10);

        Assert.DoesNotContain(new DeviceBrowser(player).ListFolder("\\MUSIC"), e => e.Name.Contains("~tdpart~", StringComparison.Ordinal));
    }
}
