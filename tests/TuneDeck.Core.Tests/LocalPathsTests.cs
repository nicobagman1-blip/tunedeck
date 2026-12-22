namespace TuneDeck.Core.Tests;

public class LocalPathsTests
{
    [Theory]
    [InlineData("Song.mp3", "Song.mp3")]
    [InlineData("What? Now.mp3", "What_ Now.mp3")]
    [InlineData("a:b*c|d\"e<f>.mp3", "a_b_c_d_e_f_.mp3")]
    [InlineData("trailing.", "trailing")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.mp3", "_nul.mp3")]
    [InlineData("COM1.txt", "_COM1.txt")]
    public void SanitizeName_MakesAValidWindowsName(string name, string expected) =>
        Assert.Equal(expected, LocalPaths.SanitizeName(name));

    [Fact]
    public void SanitizeName_ShortensLongNames_KeepingTheExtension()
    {
        string result = LocalPaths.SanitizeName(new string('x', 300) + ".mp3");

        Assert.Equal(LocalPaths.MaxNameLength, result.Length);
        Assert.EndsWith(".mp3", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("..\\..\\Windows\\x.dll")]
    [InlineData("../x")]
    [InlineData("")]
    [InlineData("bad\u0001")]
    public void SanitizeName_RejectsTraversal(string name) =>
        Assert.Throws<ArgumentException>(() => LocalPaths.SanitizeName(name));

    [Fact]
    public void Combine_StaysDirectlyInsideTheFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "trash-test");

        string path = LocalPaths.Combine(folder, "Song.mp3");

        Assert.Equal(Path.Combine(Path.GetFullPath(folder), "Song.mp3"), path);
        Assert.True(LocalPaths.IsDirectlyInside(path, Path.GetFullPath(folder)));
    }

    [Fact]
    public void Combine_RejectsTraversal() =>
        Assert.Throws<ArgumentException>(() => LocalPaths.Combine(Path.GetTempPath(), "..\\evil.dll"));
}
