using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.TestSupport;

namespace TuneDeck.Core.Tests.Browsing;

/// <summary>The Device page's warnings (Q4): files the player can't play and files deeper than it reads.</summary>
public sealed class PlayerWarningsTests
{
    private static IReadOnlyList<PlayerWarning> Scan(FakeStorage player) => PlayerWarnings.Scan(new DeviceBrowser(player).Load());

    [Fact]
    public void TidyPlayer_HasNoWarnings() => Assert.Empty(Scan(Players.Walkman()));

    [Fact]
    public void UnplayableFiles_AreListedWithTheirTabAndReason()
    {
        FakeStorage player = Players.Walkman()
            .AddFile("\\MUSIC\\Band\\cover.jpg")
            .AddFile("\\AudioBooks\\Book\\01.m4b")
            .AddFile("\\MUSIC\\NoExtension");

        IReadOnlyList<PlayerWarning> warnings = Scan(player);

        Assert.Equal(["\\MUSIC\\Band\\cover.jpg", "\\MUSIC\\NoExtension", "\\AudioBooks\\Book\\01.m4b"], warnings.Select(w => w.Path));
        Assert.Equal(["Music", "Music", "Audiobooks"], warnings.Select(w => w.AreaTitle));
        Assert.All(warnings, w => Assert.Equal(WarningKinds.Unplayable, w.Kinds));
        Assert.Equal("The player can't play .jpg files. It plays MP3, WMA.", warnings[0].Reason);
        Assert.Contains("no extension", warnings[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtensionsAreMatchedIgnoringCase() =>
        Assert.Empty(Scan(Players.Walkman().AddFile("\\MUSIC\\LOUD.MP3").AddFile("\\MUSIC\\Old.Wma")));

    [Fact]
    public void FilesDeeperThanTheLimit_AreListed_AtTheLimitAreNot()
    {
        FakeStorage player = Players.Walkman()
            .AddFile("\\MUSIC\\1\\2\\3\\4\\5\\6\\ok.mp3")
            .AddFile("\\MUSIC\\1\\2\\3\\4\\5\\6\\7\\deep.mp3");

        PlayerWarning warning = Assert.Single(Scan(player));

        Assert.Equal("\\MUSIC\\1\\2\\3\\4\\5\\6\\7\\deep.mp3", warning.Path);
        Assert.Equal(WarningKinds.TooDeep, warning.Kinds);
        Assert.Equal("It is 7 folders deep. The player only reads 6 folder levels, so it won't find it.", warning.Reason);
    }

    [Fact]
    public void TheLimitComesFromTheCapabilityFile_AndAppliesToEveryTab()
    {
        FakeStorage player = new FakeStorage()
            .AddFile("\\capability_00.xml", Players.Nwz172fCapability.Replace("depth=\"6\"", "depth=\"2\"", StringComparison.Ordinal))
            .AddFile("\\MUSIC\\1\\2\\ok.mp3")
            .AddFile("\\Record\\1\\2\\3\\deep.mp3");

        PlayerWarning warning = Assert.Single(Scan(player));

        Assert.Equal("Recordings", warning.AreaTitle);
        Assert.Contains("only reads 2 folder levels", warning.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void UnplayableAndTooDeep_IsOneRowWithBothReasons()
    {
        PlayerWarning warning = Assert.Single(Scan(Players.Walkman().AddFile("\\MUSIC\\1\\2\\3\\4\\5\\6\\7\\song.flac")));

        Assert.Equal(WarningKinds.Unplayable | WarningKinds.TooDeep, warning.Kinds);
        Assert.StartsWith("The player can't play .flac files.", warning.Reason, StringComparison.Ordinal);
        Assert.EndsWith("so it won't find it.", warning.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void FolderTooDeepToRead_IsListedAsAFolder()
    {
        string deep = "\\MUSIC\\" + string.Join("\\", Enumerable.Range(1, DeviceBrowser.MaxTreeDepth + 2));
        FakeStorage player = Players.Walkman().AddFile(deep + "\\song.mp3");

        PlayerWarning warning = Assert.Single(Scan(player));

        Assert.True(warning.IsFolder);
        Assert.Equal(WarningKinds.NotRead | WarningKinds.TooDeep, warning.Kinds);
        Assert.Equal(DeviceBrowser.MaxTreeDepth + 1, warning.Path.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void WithoutACapabilityFile_TheSafeDefaultsApply()
    {
        FakeStorage player = new FakeStorage().AddFile("\\MUSIC\\song.wma").AddFile("\\MUSIC\\song.mp3");

        PlayerWarning warning = Assert.Single(Scan(player));

        Assert.Equal("\\MUSIC\\song.wma", warning.Path);
        Assert.Equal(DeviceCapability.DefaultMaxDepth, new DeviceBrowser(player).ReadCapability().MaxDepth);
    }

    [Fact]
    public void MissingTabs_AreSkipped() =>
        Assert.Empty(Scan(new FakeStorage().AddFile("\\capability_00.xml", Players.Nwz172fCapability).AddFile("\\MUSIC\\a.mp3")));
}
