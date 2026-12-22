using TuneDeck.Core.Devices;

namespace TuneDeck.Core.Tests.Devices;

public class DevicePathTests
{
    [Theory]
    [InlineData("Song.mp3")]
    [InlineData("01 - Intro (Live).wma")]
    [InlineData("AC.DC")]
    public void IsSafeName_AcceptsOrdinaryNames(string name) => Assert.True(DevicePath.IsSafeName(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("..\\..\\x")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("bad\u0000name")]
    public void IsSafeName_RejectsTraversalAndSeparators(string? name) => Assert.False(DevicePath.IsSafeName(name));

    [Theory]
    [InlineData("\\", "MUSIC", "\\MUSIC")]
    [InlineData("\\MUSIC", "A", "\\MUSIC\\A")]
    [InlineData("\\MUSIC\\", "A", "\\MUSIC\\A")]
    public void Combine_JoinsWithOneBackslash(string folder, string name, string expected) =>
        Assert.Equal(expected, DevicePath.Combine(folder, name));

    [Fact]
    public void Combine_RefusesUnsafeName() =>
        Assert.Throws<ArgumentException>(() => DevicePath.Combine("\\MUSIC", ".."));

    [Fact]
    public void Segments_IgnoresEmptyParts() =>
        Assert.Equal(["MUSIC", "A"], DevicePath.Segments("\\MUSIC\\\\A\\"));

    [Fact]
    public void StorageSpace_UsedFigures()
    {
        var space = new StorageSpace(2000, 500);
        Assert.Equal(1500, space.UsedBytes);
        Assert.Equal(0.75, space.UsedFraction);
        Assert.Equal(0, new StorageSpace(0, 0).UsedFraction);
        Assert.Equal(0, new StorageSpace(100, 200).UsedBytes);
    }
}
