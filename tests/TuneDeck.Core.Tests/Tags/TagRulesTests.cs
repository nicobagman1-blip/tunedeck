using TuneDeck.Core.Browsing;
using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Transfers;
using TuneDeck.TestSupport;

namespace TuneDeck.Core.Tests.Tags;

public class TagRulesTests
{
    private static readonly DeviceCapability Walkman = new DeviceBrowser(Players.Walkman()).ReadCapability();

    // --- Cleaning (T3) --------------------------------------------------------------------------

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  Title  ", "Title")]
    [InlineData("Line\r\nbreak", "Line break")]
    [InlineData("Tab\tand  spaces", "Tab and spaces")]
    [InlineData("Nul\0inside", "Nul inside")]
    [InlineData("Café 日本", "Café 日本")]
    public void CleanText_ReplacesControlCharactersAndTrims(string? input, string expected) =>
        Assert.Equal(expected, TagRules.CleanText(input));

    [Fact]
    public void CleanText_CapsLength()
    {
        string clean = TagRules.CleanText(new string('a', 100_000));

        Assert.Equal(TagRules.MaxTextLength, clean.Length);
    }

    [Fact]
    public void CleanText_NeverSplitsASurrogatePair()
    {
        string input = new string('a', TagRules.MaxTextLength - 1) + "😀😀";

        string clean = TagRules.CleanText(input);

        Assert.Equal(new string('a', TagRules.MaxTextLength - 1), clean);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(-3, null)]
    [InlineData(1, 1)]
    [InlineData(999, 999)]
    [InlineData(1000, null)]
    public void CleanTrackNumber_KeepsOneTo999(int? input, int? expected) =>
        Assert.Equal(expected, TagRules.CleanTrackNumber(input));

    [Theory]
    [InlineData("", true, null)]
    [InlineData("  ", true, null)]
    [InlineData("7", true, 7)]
    [InlineData(" 07 ", true, 7)]
    [InlineData("0", false, null)]
    [InlineData("1000", false, null)]
    [InlineData("-1", false, null)]
    [InlineData("1.5", false, null)]
    [InlineData("3/12", false, null)]
    [InlineData("seven", false, null)]
    public void TryParseTrackNumber(string text, bool ok, int? expected)
    {
        Assert.Equal(ok, TagRules.TryParseTrackNumber(text, out int? number));
        Assert.Equal(expected, number);
    }

    // --- Which songs ----------------------------------------------------------------------------

    [Theory]
    [InlineData("\\MUSIC\\Song.mp3")]
    [InlineData("\\MUSIC\\A\\B\\Song.WMA")]
    [InlineData("\\AudioBooks\\Book.mp3")]
    [InlineData("\\audiobooks\\Author\\Book\\01.wma")]
    public void CheckOnPlayer_MusicAndAudiobookSongs_Allowed(string path) =>
        Assert.Null(TagRules.CheckOnPlayer(Walkman, path));

    [Theory]
    [InlineData("\\AudioBooks\\Book.m4b", TagRules.NotEditable)]
    [InlineData("\\AudioBooks", TransferRules.OutsideAreas)]
    [InlineData("\\Record\\FM\\FM001.mp3", TagRules.NotEditable)]
    [InlineData("\\MUSIC\\Cover.jpg", TagRules.NotEditable)]
    [InlineData("\\MUSIC", TransferRules.OutsideAreas)]
    [InlineData("\\Other\\Song.mp3", TransferRules.OutsideAreas)]
    [InlineData("\\MUSIC\\..\\Song.mp3", TransferRules.OutsideAreas)]
    public void CheckOnPlayer_EverythingElse_Refused(string path, string reason) =>
        Assert.Equal(reason, TagRules.CheckOnPlayer(Walkman, path));

    [Fact]
    public void CheckSize_RefusesFilesOverTheCap()
    {
        Assert.Null(TagRules.CheckSize(TagRules.MaxFileBytes));
        Assert.Equal(TagRules.TooLarge, TagRules.CheckSize(TagRules.MaxFileBytes + 1));
    }

    // --- Edits ----------------------------------------------------------------------------------

    [Fact]
    public void TagEdit_SetsOnlyItsFields()
    {
        var current = new SongTags("Title", "Artist", "Album", 3);
        var edit = new TagEdit(TagFields.Artist | TagFields.Album, new SongTags("X", "New Artist", "New Album", 9));

        Assert.Equal(new SongTags("Title", "New Artist", "New Album", 3), edit.ApplyTo(current));
    }

    [Fact]
    public void TagEdit_All_ReplacesEverything_AndCleans()
    {
        var edit = new TagEdit(TagFields.All, new SongTags(" New\n", string.Empty, string.Empty, 0));

        Assert.Equal(new SongTags("New", string.Empty, string.Empty, null), edit.ApplyTo(new SongTags("T", "A", "B", 1)));
    }
}
