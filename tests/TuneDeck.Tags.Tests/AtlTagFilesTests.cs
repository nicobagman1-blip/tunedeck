using ATL;
using TuneDeck.Core.Tags;
using TuneDeck.TestSupport;

namespace TuneDeck.Tags.Tests;

public sealed class AtlTagFilesTests : IDisposable
{
    private static readonly SongTags Full = new("Café – Ünïcødé 日本", "The Artist", "First Album", 7);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tunedeck-tag-tests", Guid.NewGuid().ToString("N"));
    private readonly AtlTagFiles _tags = new();

    public AtlTagFilesTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // --- MP3 -------------------------------------------------------------------------------------

    [Fact]
    public void Mp3_WithoutTags_ReadsEmpty() =>
        Assert.Equal(SongTags.Empty, TagRules.Clean(_tags.Read(Save("plain.mp3", AudioFixtures.Mp3()))));

    [Fact]
    public void Mp3_ReadsExistingId3v2Tag()
    {
        string file = Save("tagged.mp3", AudioFixtures.Mp3(AudioFixtures.Id3v23(("TIT2", "Old title"), ("TPE1", "Old artist"), ("TRCK", "3/12"))));

        SongTags read = TagRules.Clean(_tags.Read(file));

        Assert.Equal(new SongTags("Old title", "Old artist", string.Empty, 3), read);
    }

    [Fact]
    public void Mp3_RoundTrip_AllFourFields()
    {
        string file = Save("song.mp3", AudioFixtures.Mp3());

        _tags.Write(file, Full);

        Assert.Equal(Full, _tags.Read(file));
    }

    [Fact]
    public void Mp3_Write_UsesId3v23()
    {
        string file = Save("song.mp3", AudioFixtures.Mp3(AudioFixtures.Id3v23(("TIT2", "Old"))));

        _tags.Write(file, Full);

        byte[] bytes = File.ReadAllBytes(file);
        Assert.Equal("ID3"u8.ToArray(), bytes[..3]);
        Assert.Equal(3, bytes[3]);
    }

    [Fact]
    public void Mp3_Write_KeepsTagsTuneDeckDoesNotEdit()
    {
        string file = Save("song.mp3", AudioFixtures.Mp3(AudioFixtures.Id3v23(("TIT2", "Old"), ("TCON", "Jazz"), ("TYER", "1999"))));

        _tags.Write(file, Full);

        var track = new Track(file);
        Assert.Equal("Jazz", track.Genre);
        Assert.Equal(1999, track.Year);
    }

    [Fact]
    public void Mp3_Write_KeepsTheAudio()
    {
        byte[] audio = AudioFixtures.Mp3();
        string file = Save("song.mp3", audio);

        _tags.Write(file, Full);

        byte[] after = File.ReadAllBytes(file);
        Assert.Equal(audio, after[^audio.Length..]);
    }

    [Fact]
    public void Mp3_EmptyFields_ClearTheTags()
    {
        string file = Save("song.mp3", AudioFixtures.Mp3());
        _tags.Write(file, Full);

        _tags.Write(file, SongTags.Empty);

        Assert.Equal(SongTags.Empty, TagRules.Clean(_tags.Read(file)));
    }

    // --- WMA -------------------------------------------------------------------------------------

    [Fact]
    public void Wma_ReadsTitleAndAuthor()
    {
        string file = Save("song.wma", AudioFixtures.Wma("Wma title", "Wma artist"));

        SongTags read = TagRules.Clean(_tags.Read(file));

        Assert.Equal("Wma title", read.Title);
        Assert.Equal("Wma artist", read.Artist);
    }

    [Fact]
    public void Wma_RoundTrip_AllFourFields()
    {
        string file = Save("song.wma", AudioFixtures.Wma("Old", "Old"));

        _tags.Write(file, Full);

        Assert.Equal(Full, _tags.Read(file));
    }

    [Fact]
    public void Wma_WithoutTags_RoundTrip()
    {
        string file = Save("song.wma", AudioFixtures.Wma());

        _tags.Write(file, Full);

        Assert.Equal(Full, _tags.Read(file));
    }

    // --- Reading never changes the file ---------------------------------------------------------------

    [Theory]
    [InlineData("song.mp3")]
    [InlineData("song.wma")]
    public void Read_LeavesTheFileUntouched(string name)
    {
        byte[] content = name.EndsWith(".mp3", StringComparison.Ordinal) ? AudioFixtures.Mp3() : AudioFixtures.Wma("T", "A");
        string file = Save(name, content);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        DateTime written = File.GetLastWriteTimeUtc(file);

        _tags.Read(file);

        Assert.Equal(content, File.ReadAllBytes(file));
        Assert.Equal(written, File.GetLastWriteTimeUtc(file));
        File.SetAttributes(file, FileAttributes.Normal);
    }

    // --- Malformed and oversized tags (T3) -------------------------------------------------------

    public static TheoryData<string, byte[]> Malformed() => new()
    {
        { "tag size beyond the file", AudioFixtures.Mp3(AudioFixtures.Id3Header(0x0FFF_FFFF)) },
        { "frame size beyond the tag", AudioFixtures.Mp3([.. AudioFixtures.Id3Header(20), .. "TIT2"u8, 0x7F, 0xFF, 0xFF, 0xFF, 0, 0, .. "SECRET-TAG"u8]) },
        { "header only", AudioFixtures.Id3Header(100) },
        { "garbage", [.. "SECRET-TAG"u8, .. Enumerable.Range(0, 5000).Select(i => (byte)(i * 7))] },
        { "empty file", [] },
        { "asf header cut short", AudioFixtures.Wma("SECRET-TAG", "SECRET-TAG")[..60] },
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void Read_MalformedFile_ReturnsOrThrowsTagExceptionOnly(string description, byte[] content)
    {
        string extension = description.StartsWith("asf", StringComparison.Ordinal) ? ".wma" : ".mp3";
        string file = Save("bad" + extension, content);

        Exception? ex = Record.Exception(() => TagRules.Clean(_tags.Read(file)));

        Assert.True(ex is null or TagException, $"{description}: {ex?.GetType().Name}");
        Assert.DoesNotContain("SECRET-TAG", ex?.Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void Write_MalformedFile_SucceedsOrThrowsTagExceptionOnly(string description, byte[] content)
    {
        string extension = description.StartsWith("asf", StringComparison.Ordinal) ? ".wma" : ".mp3";
        string file = Save("bad" + extension, content);

        Exception? ex = Record.Exception(() => _tags.Write(file, Full));

        Assert.True(ex is null or TagException, $"{description}: {ex?.GetType().Name}");
        Assert.DoesNotContain("SECRET-TAG", ex?.Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_HugeTitle_IsCappedWhenCleaned()
    {
        string file = Save("long.mp3", AudioFixtures.Mp3(AudioFixtures.Id3v23(("TIT2", new string('x', 100_000)))));

        SongTags read = TagRules.Clean(_tags.Read(file));

        Assert.Equal(TagRules.MaxTextLength, read.Title.Length);
    }

    [Fact]
    public void Read_MissingFile_ThrowsTagException() =>
        Assert.Throws<TagException>(() => _tags.Read(Path.Combine(_folder, "missing.mp3")));

    [Fact]
    public void Write_ReadOnlyFile_ThrowsTagException()
    {
        string file = Save("locked.mp3", AudioFixtures.Mp3());
        File.SetAttributes(file, FileAttributes.ReadOnly);

        Assert.Throws<TagException>(() => _tags.Write(file, Full));

        File.SetAttributes(file, FileAttributes.Normal);
    }

    private string Save(string name, byte[] content)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, content);
        return path;
    }
}
