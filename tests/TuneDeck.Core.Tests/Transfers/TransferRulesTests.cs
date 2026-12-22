using TuneDeck.Core.Capabilities;
using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Transfers;

public class TransferRulesTests
{
    private static readonly DeviceCapability Walkman =
        new(["mp3", "wma"], "\\MUSIC\\", 6, "NWZ-B172F", CapabilitySource.CapabilityFile, null);

    [Theory]
    [InlineData("Song.mp3", "\\MUSIC")]
    [InlineData("Song.WMA", "\\MUSIC\\A\\B")]
    [InlineData("Chapter 1.mp3", "\\AudioBooks\\Book")]
    [InlineData("Deep.mp3", "\\MUSIC\\1\\2\\3\\4\\5\\6")]
    public void CheckAdd_Allows(string file, string folder) => Assert.Null(TransferRules.CheckAdd(Walkman, file, folder));

    [Fact]
    public void CheckAdd_UnplayableFormat_SaysWhatThePlayerPlays() =>
        Assert.Equal("The player can't play .flac files. It plays MP3, WMA.", TransferRules.CheckAdd(Walkman, "a.flac", "\\MUSIC"));

    [Fact]
    public void CheckAdd_NoExtension_Refused() =>
        Assert.StartsWith("This file has no extension", TransferRules.CheckAdd(Walkman, "README", "\\MUSIC"), StringComparison.Ordinal);

    [Fact]
    public void CheckAdd_TooDeep_Refused() =>
        Assert.Contains("7 folders deep", TransferRules.CheckAdd(Walkman, "a.mp3", "\\MUSIC\\1\\2\\3\\4\\5\\6\\7"), StringComparison.Ordinal);

    [Theory]
    [InlineData("\\")]
    [InlineData("\\DCIM")]
    [InlineData("\\MUSIC\\..\\DCIM")]
    public void CheckAdd_OutsideContentFolders_Refused(string folder) =>
        Assert.Equal(TransferRules.OutsideAreas, TransferRules.CheckAdd(Walkman, "a.mp3", folder));

    [Fact]
    public void CheckAdd_Recordings_Refused() =>
        Assert.Equal(TransferRules.AddOnlyToMusic, TransferRules.CheckAdd(Walkman, "a.mp3", "\\Record\\Voice"));

    [Fact]
    public void CheckAdd_PartialPrefix_Refused() =>
        Assert.Equal(TransferRules.InvalidName, TransferRules.CheckAdd(Walkman, "~tdpart~a.mp3", "\\MUSIC"));

    [Fact]
    public void CheckAdd_UsesTheCapabilityFormats()
    {
        DeviceCapability defaults = DeviceCapability.Defaults(CapabilitySource.DefaultsFileMissing, "test");

        Assert.NotNull(TransferRules.CheckAdd(defaults, "a.wma", "\\MUSIC"));
        Assert.Null(TransferRules.CheckAdd(defaults, "a.mp3", "\\MUSIC"));
    }

    [Theory]
    [InlineData("\\MUSIC")]
    [InlineData("\\AudioBooks")]
    [InlineData("\\Record")]
    [InlineData("\\Setup.exe")]
    [InlineData("\\")]
    [InlineData("\\DCIM\\x.jpg")]
    public void CheckExisting_RefusesContentFoldersAndEverythingOutside(string path) =>
        Assert.NotNull(TransferRules.CheckExisting(Walkman, path));

    [Fact]
    public void CheckExisting_ProtectedFile_SaysSo() =>
        Assert.Equal(TransferRules.ProtectedFile, TransferRules.CheckExisting(Walkman, "\\capability_00.xml"));

    [Fact]
    public void CheckExisting_RecordingsCanBeChanged() =>
        Assert.Null(TransferRules.CheckExisting(Walkman, "\\Record\\FM\\FM001.mp3"));

    [Fact]
    public void CheckRename_ExtensionChange_Refused() =>
        Assert.Equal(TransferRules.ExtensionChanged, TransferRules.CheckRename(Walkman, "\\MUSIC\\a.mp3", isFolder: false, "a.wma"));

    [Fact]
    public void CheckRename_Folder_AnyValidName() =>
        Assert.Null(TransferRules.CheckRename(Walkman, "\\MUSIC\\A", isFolder: true, "B.mp3"));

    [Fact]
    public void CheckNewFolder_AtLimit()
    {
        Assert.Null(TransferRules.CheckNewFolder(Walkman, "\\MUSIC\\1\\2\\3\\4\\5", "6"));
        Assert.NotNull(TransferRules.CheckNewFolder(Walkman, "\\MUSIC\\1\\2\\3\\4\\5\\6", "7"));
    }

    [Fact]
    public void CheckMove_Rules()
    {
        Assert.Null(TransferRules.CheckMove(Walkman, "\\MUSIC\\a.mp3", false, 0, "\\MUSIC\\B"));
        Assert.Equal(TransferRules.OtherArea, TransferRules.CheckMove(Walkman, "\\MUSIC\\a.mp3", false, 0, "\\AudioBooks"));
        Assert.Equal(TransferRules.IntoItself, TransferRules.CheckMove(Walkman, "\\MUSIC\\A", true, 0, "\\MUSIC\\A\\B"));
        Assert.Equal(TransferRules.SameFolder, TransferRules.CheckMove(Walkman, "\\MUSIC\\A\\a.mp3", false, 0, "\\music\\a"));
        Assert.Null(TransferRules.CheckMove(Walkman, "\\MUSIC\\A", true, 1, "\\MUSIC\\1\\2\\3\\4"));
        Assert.NotNull(TransferRules.CheckMove(Walkman, "\\MUSIC\\A", true, 2, "\\MUSIC\\1\\2\\3\\4"));
        Assert.Equal(TransferRules.OutsideAreas, TransferRules.CheckMove(Walkman, "\\MUSIC\\a.mp3", false, 0, "\\"));
    }
}
