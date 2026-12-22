using TuneDeck.Core.Arrange;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Tags;

namespace TuneDeck.Core.Tests.Arrange;

public class SongNamesTests
{
    // --- Noise (Q9) -----------------------------------------------------------------------------

    [Theory]
    [InlineData("Perfect (Official Video)", "Perfect")]
    [InlineData("Perfect [Official Lyric Video]", "Perfect")]
    [InlineData("Baby Bird (Visualiser)", "Baby Bird")]
    [InlineData("Baby Bird (Visualizer)", "Baby Bird")]
    [InlineData("Song (Official Audio)", "Song")]
    [InlineData("Song [Lyrics]", "Song")]
    [InlineData("Song (Lyric Video)", "Song")]
    [InlineData("Song (Official Music Video) [HD]", "Song")]
    [InlineData("Song (Official Video & Lyrics)", "Song")]
    [InlineData("Song {Audio}", "Song")]
    [InlineData("Song (Official 4K Video)", "Song")]
    [InlineData("Song - Official Video", "Song")]
    [InlineData("Song | Official Audio", "Song")]
    [InlineData("Song [dQw4w9WgXcQ]", "Song")]
    [InlineData("Song (feat. Someone) (Official Video)", "Song (feat. Someone)")]
    [InlineData("Song (mp3.pm)", "Song")]
    [InlineData("Song [www.Example.com]", "Song")]
    [InlineData("Snake_Case_Title", "Snake Case Title")]
    public void StripNoise_RemovesVideoSiteNoise(string input, string expected) =>
        Assert.Equal(expected, SongNames.StripNoise(input));

    [Theory]
    [InlineData("Song (Live)")]
    [InlineData("Song (Acoustic Version)")]
    [InlineData("Song (Remastered 2011)")]
    [InlineData("Song (feat. Someone)")]
    [InlineData("Song (Music)")]
    [InlineData("Song [Instrumental]")]
    [InlineData("Video Killed the Radio Star")]
    [InlineData("Official")]
    [InlineData("(Official Video)")]
    [InlineData("Song (Mr.Big)")]
    [InlineData("Has spaces_and_underscores")]
    public void StripNoise_KeepsRealInformation(string input) =>
        Assert.Equal(input, SongNames.StripNoise(input));

    [Fact]
    public void StripNoise_JoinsSpacesLeftBehind() =>
        Assert.Equal("A B", SongNames.StripNoise("A (Official Video) B"));

    // --- Parsing "Artist - Title" ---------------------------------------------------------------

    [Theory]
    [InlineData("Ed Sheeran - Perfect [Official Lyric Video].mp3", "Ed Sheeran", "Perfect", null)]
    [InlineData("Autoheart - Baby Bird (Visualiser).mp3", "Autoheart", "Baby Bird", null)]
    [InlineData("Artist – Title.mp3", "Artist", "Title", null)]
    [InlineData("Artist — Title.wma", "Artist", "Title", null)]
    [InlineData("Artist - Title - Official Video.mp3", "Artist", "Title", null)]
    [InlineData("Artist - Song - Part 2.mp3", "Artist", "Song - Part 2", null)]
    [InlineData("Just A Title.mp3", "", "Just A Title", null)]
    [InlineData("01 - Title.mp3", "", "Title", 1)]
    [InlineData("07. Artist - Title.mp3", "Artist", "Title", 7)]
    [InlineData("12_Title.mp3", "", "Title", 12)]
    [InlineData("7 Rings.mp3", "", "7 Rings", null)]
    [InlineData("1979 - Smashing.mp3", "1979", "Smashing", null)]
    [InlineData("Artist-Title.mp3", "", "Artist-Title", null)]
    [InlineData(" - Title.mp3", "", "Title", null)]
    [InlineData("Artist - .mp3", "", "Artist", null)]
    [InlineData("Lost_Society_-_No_Absolution_2020_(mp3.pm).mp3", "Lost Society", "No Absolution 2020", null)]
    public void Parse_SplitsArtistTitleAndTrack(string fileName, string artist, string title, int? track)
    {
        NameParts parts = SongNames.Parse(fileName);

        Assert.Equal(new NameParts(artist, title, track), parts);
    }

    [Fact]
    public void Parse_CleansControlCharactersAndCaps()
    {
        NameParts parts = SongNames.Parse("Art\u0001ist - " + new string('t', 400) + ".mp3");

        Assert.Equal("Art ist", parts.Artist);
        Assert.True(parts.Title.Length <= TagRules.MaxTextLength);
    }

    // --- Safe names for the player (T1, T4) -----------------------------------------------------

    [Theory]
    [InlineData("AC/DC", "AC-DC")]
    [InlineData("What?", "What")]
    [InlineData("Say \"Hi\"", "Say 'Hi'")]
    [InlineData("A: B", "A - B")]
    [InlineData("A*B<C>D|E", "AB C D-E")]
    [InlineData("Trailing dots...", "Trailing dots")]
    [InlineData("  spaced  ", "spaced")]
    [InlineData("..", "")]
    [InlineData("...", "")]
    [InlineData("?", "")]
    [InlineData("~tdpart~Song", "tdpart~Song")]
    [InlineData("Back\\slash", "Back-slash")]
    public void SafeSegment_MakesNamesThePlayerAccepts(string input, string expected)
    {
        string safe = SongNames.SafeSegment(input, 100);

        Assert.Equal(expected, safe);
        Assert.True(safe.Length == 0 || DevicePath.IsValidNewName(safe));
    }

    [Fact]
    public void SafeSegment_CapsLengthWithoutTrailingSpaceOrDot()
    {
        string safe = SongNames.SafeSegment(new string('a', 9) + " . " + new string('b', 50), 11);

        Assert.Equal(new string('a', 9), safe);
        Assert.True(DevicePath.IsValidNewName(safe));
    }

    [Theory]
    [InlineData(3, "Perfect", ".mp3", "03 - Perfect.mp3")]
    [InlineData(123, "Long", ".mp3", "123 - Long.mp3")]
    [InlineData(null, "Perfect", ".MP3", "Perfect.MP3")]
    [InlineData(1, "AC/DC?", ".wma", "01 - AC-DC.wma")]
    public void FileName_BuildsNnDashTitle(int? track, string title, string extension, string expected) =>
        Assert.Equal(expected, SongNames.FileName(track, title, extension));

    [Fact]
    public void FileName_IsEmptyWhenTheTitleHasNoUsableCharacters() =>
        Assert.Equal(string.Empty, SongNames.FileName(1, "???", ".mp3"));

    [Fact]
    public void FileName_StaysWithinTheNameCap()
    {
        string name = SongNames.FileName(1, new string('x', 300), ".mp3");

        Assert.True(name.Length <= SongNames.MaxFileNameLength);
        Assert.EndsWith(".mp3", name, StringComparison.Ordinal);
        Assert.True(DevicePath.IsValidNewName(name));
    }

    [Theory]
    [InlineData("Song.mp3", 2, "Song (2).mp3")]
    [InlineData("01 - Song.mp3", 10, "01 - Song (10).mp3")]
    public void Numbered_AddsACounterBeforeTheExtension(string name, int number, string expected) =>
        Assert.Equal(expected, SongNames.Numbered(name, number));
}
