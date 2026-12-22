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

    [Theory]
    [InlineData("New folder")]
    [InlineData("01 - Song (Live).mp3")]
    public void IsValidNewName_AcceptsOrdinaryNames(string name) => Assert.True(DevicePath.IsValidNewName(name));

    [Theory]
    [InlineData("a:b")]
    [InlineData("what?")]
    [InlineData("star*")]
    [InlineData("trailing.")]
    [InlineData("trailing ")]
    [InlineData(" leading")]
    [InlineData("..")]
    [InlineData("a\\b")]
    public void IsValidNewName_RejectsNamesThePlayerCannotStore(string name) => Assert.False(DevicePath.IsValidNewName(name));

    [Fact]
    public void IsValidNewName_RejectsOverlongNames() =>
        Assert.False(DevicePath.IsValidNewName(new string('a', DevicePath.MaxNewNameLength + 1)));

    [Theory]
    [InlineData("\\MUSIC\\A\\b.mp3", "\\MUSIC\\A", "b.mp3")]
    [InlineData("\\MUSIC", "\\", "MUSIC")]
    [InlineData("\\", "\\", "")]
    public void ParentAndName(string path, string parent, string name)
    {
        Assert.Equal(parent, DevicePath.Parent(path));
        Assert.Equal(name, DevicePath.Name(path));
    }

    [Theory]
    [InlineData("\\MUSIC\\A", "\\music\\", true)]
    [InlineData("\\MUSIC", "\\MUSIC", true)]
    [InlineData("\\MUSICAL", "\\MUSIC", false)]
    [InlineData("\\MUSIC", "\\MUSIC\\A", false)]
    public void IsSameOrInside(string path, string folder, bool expected) =>
        Assert.Equal(expected, DevicePath.IsSameOrInside(path, folder));

    [Theory]
    [InlineData("\\MUSIC\\A", true)]
    [InlineData("\\MUSIC\\..\\A", false)]
    [InlineData("MUSIC", false)]
    [InlineData(null, false)]
    public void IsSafePath(string? path, bool expected) => Assert.Equal(expected, DevicePath.IsSafePath(path));
}
